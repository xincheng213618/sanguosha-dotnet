#requires -Version 7.0
<#
.SYNOPSIS
Builds an isolated test scope once, then registers bulky outputs for manual cleanup.

.EXAMPLE
./tools/Test-Changed.ps1
# Optional focused smoke checks. The gameplay gate uses the fixed-seed command replay filter.

.EXAMPLE
./tools/Test-Changed.ps1 -CoreFilter @('draw-phase', 'lifecycle programs')

.EXAMPLE
./tools/Test-Changed.ps1 -Full
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [string[]] $CoreFilter,
    [switch] $Full,
    [string] $ArtifactsPath,
    [switch] $KeepArtifacts,
    [string] $CleanupDatabase = (Join-Path $PSScriptRoot 'cleanup_queue.json')
)

$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$coreProject = Join-Path $repoRoot 'tests/CardGame.Core.Tests/CardGame.Core.Tests.csproj'
$solution = Join-Path $repoRoot 'CardGame.sln'

if ([string]::IsNullOrWhiteSpace($ArtifactsPath)) {
    $normalizedRoot = $repoRoot.TrimEnd([IO.Path]::DirectorySeparatorChar).ToUpperInvariant()
    $bytes = [Text.Encoding]::UTF8.GetBytes($normalizedRoot)
    $hashBytes = [Security.Cryptography.SHA256]::HashData($bytes)
    $hash = [Convert]::ToHexString($hashBytes).Substring(0, 12).ToLowerInvariant()
    $ArtifactsPath = Join-Path ([IO.Path]::GetTempPath()) "CardGame-TestChanged-$hash"
}
$ArtifactsPath = [IO.Path]::GetFullPath($ArtifactsPath).TrimEnd([IO.Path]::DirectorySeparatorChar)
$summaryPath = Join-Path $ArtifactsPath 'summary.json'
$logRoot = Join-Path $ArtifactsPath 'logs'
$ownerPath = Join-Path $ArtifactsPath '.test-changed-owner.json'

$started = [DateTimeOffset]::Now
$steps = [Collections.Generic.List[object]]::new()
$status = 'config-error'
$message = $null
$exitCode = 1
$lock = $null
$ownsLock = $false
$ownsArtifacts = $false
$buildStarted = $false
$routine = $false
$projectHashes = @{}
$dependencyRepairs = [Collections.Generic.List[object]]::new()
$dependencyVerificationMs = 0L
$cleanup = [ordered]@{ status = 'not-needed'; queued = @(); database = [IO.Path]::GetFullPath($CleanupDatabase); message = $null }

function Assert-ArtifactOwnership {
    # Refuse source roots, drive roots and linked paths before creating or removing anything.
    $prefix = $ArtifactsPath + [IO.Path]::DirectorySeparatorChar
    if ($repoRoot.Equals($ArtifactsPath, [StringComparison]::OrdinalIgnoreCase) -or
        $repoRoot.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase) -or
        [string]::IsNullOrEmpty([IO.Path]::GetFileName($ArtifactsPath))) {
        throw 'ArtifactsPath must be a dedicated output directory, not a source ancestor or drive root.'
    }
    for ($ancestor = [IO.DirectoryInfo]::new($ArtifactsPath); $null -ne $ancestor; $ancestor = $ancestor.Parent) {
        if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "ArtifactsPath cannot pass through a linked directory: '$($ancestor.FullName)'."
        }
    }
    if (Test-Path -LiteralPath $ownerPath) {
        $owner = Get-Content -LiteralPath $ownerPath -Raw | ConvertFrom-Json
        if ($owner.formatVersion -ne 1 -or $owner.repository -ne $repoRoot -or $owner.artifactsPath -ne $ArtifactsPath) {
            throw "ArtifactsPath is owned by a different checkout: '$ArtifactsPath'."
        }
    }
    elseif (Test-Path -LiteralPath $summaryPath) {
        $previous = Get-Content -LiteralPath $summaryPath -Raw | ConvertFrom-Json
        if ($previous.repository -ne $repoRoot -or $previous.artifactsPath -ne $ArtifactsPath) {
            throw "Existing verification outputs have a different owner: '$ArtifactsPath'."
        }
    }
    elseif ((Test-Path -LiteralPath $ArtifactsPath) -and
        @(Get-ChildItem -LiteralPath $ArtifactsPath -Force | Where-Object Name -ne '.test-changed.lock').Count -gt 0) {
        throw "ArtifactsPath is not empty and has no matching verification owner: '$ArtifactsPath'."
    }
}

function Register-VerificationOutputs {
    Assert-ArtifactOwnership
    $resolvedRoot = (Resolve-Path -LiteralPath $ArtifactsPath).Path
    $targets = @(foreach ($name in @('bin', 'obj', 'renders')) {
        $candidate = Join-Path $resolvedRoot $name
        if (Test-Path -LiteralPath $candidate) { $candidate }
    })
    if ($targets.Count -eq 0) { return }
    & python -B (Join-Path $PSScriptRoot 'cleanup_temp.py') --database $cleanup.database --add @targets --root $resolvedRoot --lock-root $resolvedRoot --reason "Test-Changed verification output ($status); safe to clean after inspection."
    if ($LASTEXITCODE -ne 0) { throw "Could not register outputs in '$($cleanup.database)'. Retained '$ArtifactsPath'." }
    $cleanup.queued = $targets
    $cleanup.status = 'queued'
}

function Invoke-LoggedStep {
    param([string] $Name, [string] $LogName, [scriptblock] $Action)
    $stepStarted = [DateTimeOffset]::Now
    $logPath = Join-Path $logRoot $LogName
    Write-Host "==> $Name"
    $global:LASTEXITCODE = 0
    try {
        & $Action 2>&1 | Tee-Object -LiteralPath $logPath | Out-Host
        $code = if ($null -eq $global:LASTEXITCODE) { 0 } else { $global:LASTEXITCODE }
    }
    catch {
        $_ | Out-String | Tee-Object -LiteralPath $logPath -Append | Out-Host
        $code = 1
    }
    $ended = [DateTimeOffset]::Now
    $steps.Add([ordered]@{
        name = $Name; status = $(if ($code -eq 0) { 'passed' } else { 'failed' })
        exitCode = $code; durationMs = [int64]($ended - $stepStarted).TotalMilliseconds
        log = $logPath
    })
    return $code
}

function Sync-TestProjectDependencies {
    param([string] $Assembly)
    $manifestPath = [IO.Path]::ChangeExtension($Assembly, '.deps.json')
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json -AsHashtable
    $target = $manifest.targets[$manifest.runtimeTarget.name]
    if ($null -eq $target) { throw "Missing runtime target in '$manifestPath'." }
    $testOutput = [IO.Path]::GetDirectoryName($Assembly)
    foreach ($library in $manifest.libraries.GetEnumerator()) {
        if ($library.Value.type -ne 'project') { continue }
        $project = ($library.Key -split '/')[0]
        if ($project -notmatch '^[A-Za-z0-9_.-]+$' -or $project -in @('.', '..')) {
            throw "Invalid project output name '$project'."
        }
        $runtime = $target[$library.Key].runtime
        if ($null -eq $runtime) { continue }
        foreach ($asset in $runtime.Keys) {
            if (-not $asset.EndsWith('.dll', [StringComparison]::OrdinalIgnoreCase)) { continue }
            if ([IO.Path]::GetFileName($asset) -ne $asset) { throw "Invalid project runtime asset '$asset'." }
            $compiled = [IO.Path]::GetFullPath((Join-Path $ArtifactsPath "bin/$project/release/$asset"))
            $copy = [IO.Path]::GetFullPath((Join-Path $testOutput $asset))
            if ($compiled.Equals($copy, [StringComparison]::OrdinalIgnoreCase)) { continue }
            foreach ($path in @($compiled, $copy)) {
                for ($item = [IO.FileInfo]::new($path); $null -ne $item; $item = $(if ($item -is [IO.FileInfo]) { $item.Directory } else { $item.Parent })) {
                    if ($item.Exists -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                        throw "Linked dependency output refused: '$path'."
                    }
                }
            }
            if (-not $projectHashes.ContainsKey($compiled)) {
                $projectHashes[$compiled] = (Get-FileHash -LiteralPath $compiled -Algorithm SHA256).Hash
            }
            $expected = $projectHashes[$compiled]
            $actual = if (Test-Path -LiteralPath $copy) { (Get-FileHash -LiteralPath $copy -Algorithm SHA256).Hash } else { $null }
            if ($actual -eq $expected) { continue }
            # MSBuild can retain a bad copy when size and mtime still match.
            # Repair only this build's project dependency, under its artifact lease.
            [IO.File]::Copy($compiled, $copy, $true)
            if ((Get-FileHash -LiteralPath $copy -Algorithm SHA256).Hash -ne $expected) {
                throw "Project dependency copy still differs from '$compiled': '$copy'."
            }
            $dependencyRepairs.Add([ordered]@{ source = $compiled; copy = $copy; sha256 = $expected; previousSha256 = $actual })
            Write-Host "Repaired project dependency copy: $copy"
        }
    }
}

function Find-TestAssembly {
    param([string] $AssemblyName)
    $projectName = [IO.Path]::GetFileNameWithoutExtension($AssemblyName)
    $projectOutput = Join-Path $ArtifactsPath "bin/$projectName/release"
    $assemblyPath = Join-Path $projectOutput $AssemblyName
    $runtimeName = [IO.Path]::ChangeExtension($AssemblyName, '.runtimeconfig.json')
    if (-not (Test-Path -LiteralPath $assemblyPath) -or
        -not (Test-Path -LiteralPath (Join-Path $projectOutput $runtimeName))) {
        throw "The selected project has no runnable Release output at '$assemblyPath'."
    }
    $verification = [Diagnostics.Stopwatch]::StartNew()
    try { Sync-TestProjectDependencies $assemblyPath }
    finally { $script:dependencyVerificationMs += $verification.ElapsedMilliseconds }
    return $assemblyPath
}

function Invoke-TestAssembly {
    param([string] $Assembly, [string] $Scope, [string[]] $Filters, [switch] $RunFull)
    [string[]] $testArguments = @()
    if ($VerbosePreference -eq 'Continue') { $testArguments += '--verbose' }
    if ($RunFull) {
        return Invoke-LoggedStep "$Scope full checks" "$($Scope.ToLowerInvariant())-full.log" { & dotnet $Assembly @testArguments }
    }
    $filterArguments = @($Filters | ForEach-Object { "--filter=$_" })
    return Invoke-LoggedStep "$Scope selected checks ($($Filters.Count) filters, union)" "$($Scope.ToLowerInvariant())-selected.log" {
        & dotnet $Assembly @testArguments @filterArguments
    }
}

try {
    Assert-ArtifactOwnership
    [IO.Directory]::CreateDirectory($ArtifactsPath) | Out-Null
    try {
        $lockPath = Join-Path $ArtifactsPath '.test-changed.lock'
        $lock = [IO.File]::Open($lockPath, [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
        $ownsLock = $true
    }
    catch [IO.IOException] {
        $status = 'lock-busy'
        $message = "Another Test-Changed run owns '$ArtifactsPath'."
        throw
    }
    Assert-ArtifactOwnership
    [ordered]@{ formatVersion = 1; repository = $repoRoot; artifactsPath = $ArtifactsPath } |
        ConvertTo-Json | Set-Content -LiteralPath $ownerPath -Encoding utf8
    $ownsArtifacts = $true
    [IO.Directory]::CreateDirectory($logRoot) | Out-Null

    $CoreFilter = @($CoreFilter | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
    if ($Full -and $PSBoundParameters.ContainsKey('CoreFilter')) {
        throw '-Full cannot be combined with -CoreFilter.'
    }
    if (-not $Full -and $CoreFilter.Count -eq 0) {
        if ($PSBoundParameters.ContainsKey('CoreFilter')) {
            throw 'Explicit filters cannot all be empty.'
        }
        $routine = $true
        $routineScope = Import-PowerShellDataFile -LiteralPath (Join-Path $PSScriptRoot 'VerificationScopes.psd1')
        $CoreFilter = @($routineScope.Core)
        Write-Host 'Running the configured smoke checks from VerificationScopes.psd1.'
    }
    $CoreFilter = @($CoreFilter | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
    if (-not $Full -and $CoreFilter.Count -eq 0) {
        throw 'The selected verification scope is empty.'
    }

    $status = 'run-failed'
    $buildTarget = if ($Full) { $solution } else { $coreProject }
    $buildStarted = $true
    $buildCode = Invoke-LoggedStep 'Build selected scope' 'build.log' {
        & dotnet build $buildTarget -c Release --artifacts-path $ArtifactsPath
    }
    if ($buildCode -ne 0) {
        $status = 'build-failed'
        $message = 'The selected scope did not build; checks were not started.'
    }
    else {
        $coreAssembly = Find-TestAssembly 'CardGame.Core.Tests.dll'
        $testCode = Invoke-TestAssembly $coreAssembly 'Core' $CoreFilter -RunFull:$Full
        if ($testCode -eq 0) { $status = 'passed'; $exitCode = 0 }
        else { $status = 'test-failed'; $message = 'One or more selected checks failed.' }
    }
}
catch {
    if ($null -eq $message) { $message = $_.Exception.Message }
    Write-Host "ERROR: $message" -ForegroundColor Red
}
finally {
    if ($ownsArtifacts -and $buildStarted) {
        try {
            Register-VerificationOutputs
            if ($KeepArtifacts) { Write-Host '-KeepArtifacts is no longer needed; outputs remain until manual cleanup.' }
        }
        catch {
            $cleanup.status = 'registration-failed'
            $cleanup.message = $_.Exception.Message
            if ($status -eq 'passed') { $status = 'cleanup-registration-failed'; $message = $cleanup.message }
            $exitCode = 1
            Write-Warning "Cleanup registration failed: $($cleanup.message)"
        }
    }
    $ended = [DateTimeOffset]::Now
    $summary = [ordered]@{
        status = $status
        mode = $(if ($Full) { 'full' } elseif ($routine) { 'routine' } else { 'targeted' })
        repository = $repoRoot
        artifactsPath = $ArtifactsPath
        coreFilters = @($CoreFilter)
        startedAt = $started.ToString('O')
        durationMs = [int64]($ended - $started).TotalMilliseconds
        message = $message
        results = @($steps)
        dependencyVerificationMs = $dependencyVerificationMs
        dependencyRepairs = @($dependencyRepairs)
        cleanup = $cleanup
    }
    try {
        if ($ownsArtifacts) {
            $summary | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $summaryPath -Encoding utf8
            Write-Host "Summary: $summaryPath"
        }
    }
    finally {
        if ($null -ne $lock) { $lock.Dispose() }
    }
    Write-Host "Status: $status"
}
exit $exitCode
