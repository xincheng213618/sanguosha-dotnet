#requires -Version 7.0
[CmdletBinding()]
param(
    [ValidateRange(1024, 65535)][int] $Port = 5088,
    [switch] $Lan,
    [switch] $NoOpen
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$webRoot = Join-Path $repoRoot 'src/CardGame.Web'
$serverRoot = Join-Path $repoRoot 'src/CardGame.Server'
$project = Join-Path $serverRoot 'CardGame.Server.csproj'
# Per-port builds let the user try a new version while an earlier game is running.
$runtime = Join-Path $repoRoot ".artifacts/web/$Port"
$site = Join-Path $runtime 'site'
$build = Join-Path $runtime 'server'
$loopback = "http://127.0.0.1:$Port"
$listenAddress = if ($Lan) { "http://0.0.0.0:$Port" } else { $loopback }
$browserAddress = $loopback

function Open-CardWebClient {
    Write-Host "Play: $browserAddress/"
    if (-not $NoOpen) { Start-Process -FilePath "$browserAddress/" }
}

Push-Location -LiteralPath $repoRoot
try {
    # Reopening Play should never replace a server with active room sessions.
    $existing = $null
    try {
        $existing = Invoke-WebRequest -Uri "$loopback/" -MaximumRedirection 0 -TimeoutSec 2 -NoProxy -ErrorAction Stop
    } catch { }
    if ($existing) {
        $game = $existing.Content.Contains('name="application-name" content="CardGame.Web"')
        if ($game -and -not $existing.Content.Contains('name="card-client" content="web"') -and
            -not $PSBoundParameters.ContainsKey('Port') -and -not $Lan) {
            Write-Host 'An earlier game is still open. Reusing a separate port for the new client.'
            & $PSCommandPath -Port 5098 -NoOpen:$NoOpen
            return
        }
        if (-not $Lan -and $game) {
            Write-Host 'The game is already running. Stop it with Ctrl+C in its original terminal to rebuild.'
            Open-CardWebClient
            return
        }
        throw "Port $Port is already in use. Stop the previous server or specify -Port with a free port."
    }
    $npm = if ($IsWindows) { 'npm.cmd' } else { 'npm' }
    if (-not (Get-Command $npm -ErrorAction SilentlyContinue)) { throw 'Install Node.js with npm first.' }
    Push-Location -LiteralPath $webRoot
    try {
        $installed = Join-Path $webRoot 'node_modules/.package-lock.json'
        $locked = Get-Item -LiteralPath 'package-lock.json'
        if (-not (Test-Path -LiteralPath $installed) -or (Get-Item -LiteralPath $installed).LastWriteTimeUtc -lt $locked.LastWriteTimeUtc) {
            & $npm ci --no-audit --no-fund
            if ($LASTEXITCODE -ne 0) { throw 'Web dependency installation failed.' }
        }
        $stamp = Join-Path $runtime 'inputs.sha256'
        $inputs = @(Get-ChildItem -LiteralPath 'src','public' -File -Recurse) +
            @(Get-ChildItem -LiteralPath '../CardGame.Wpf/Assets/Audio' -Filter '*.wav' -File) +
            @(Get-ChildItem -LiteralPath '../CardGame.Wpf/Assets/Cards' -Filter '*.png' -File) +
            @(Get-Item -LiteralPath 'index.html','vite.config.ts','tsconfig.json','package.json','package-lock.json')
        $manifest = ($inputs | Sort-Object FullName | ForEach-Object {
            "$($_.FullName) $($_.Length) $($_.LastWriteTimeUtc.Ticks)"
        }) -join "`n"
        $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($manifest)))
        if (-not (Test-Path -LiteralPath (Join-Path $site 'index.html')) -or
            -not (Test-Path -LiteralPath $stamp) -or (Get-Content -LiteralPath $stamp -Raw).Trim() -ne $hash) {
            & $npm run build -- --outDir $site
            if ($LASTEXITCODE -ne 0) { throw 'Web client build failed.' }
            Set-Content -LiteralPath $stamp -Value $hash -Encoding ascii
        }
    }
    finally { Pop-Location }
    & dotnet build $project --configuration Release --artifacts-path $build --nologo --verbosity quiet
    if ($LASTEXITCODE -ne 0) { throw 'Server build failed.' }
    $server = Join-Path $build 'bin/CardGame.Server/release/CardGame.Server.dll'

    if ($Lan) {
        Write-Host "LAN enabled. Other players can open http://<this computer's LAN address>:$Port/ on the same trusted network."
        # Open the LAN address locally, so invite links also work on other devices.
        $addresses = foreach ($adapter in [Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces()) {
            if ($adapter.OperationalStatus -ne 'Up' -or $adapter.NetworkInterfaceType -notin 'Wireless80211','Ethernet') { continue }
            $info = $adapter.GetIPProperties()
            foreach ($entry in $info.UnicastAddresses) {
                $ip = $entry.Address.ToString()
                if ($ip -match '^(10\.|192\.168\.|172\.(1[6-9]|2[0-9]|3[01])\.)') {
                    [pscustomobject]@{ Gateway = $info.GatewayAddresses.Count -gt 0; Url = "http://${ip}:$Port" }
                }
            }
        }
        $options = @($addresses | Sort-Object Gateway -Descending)
        if ($options.Count) {
            $browserAddress = $options[0].Url
            foreach ($option in $options) { Write-Host "LAN: $($option.Url)/" }
        }
    }
    Write-Host 'Keep this terminal open while playing. Ctrl+C stops the server and ends its in-memory matches.'
    $started = $false
    & dotnet $server --contentRoot $serverRoot --WebClientRoot $site --urls $listenAddress --Logging:LogLevel:Default Warning --Logging:LogLevel:Microsoft.Hosting.Lifetime Information |
        ForEach-Object {
            Write-Host $_
            if (-not $started -and $_ -match 'Now listening on:') {
                $started = $true
                Open-CardWebClient
            }
        }
    if ($LASTEXITCODE -ne 0) { throw 'The game server exited with an error.' }
}
finally { Pop-Location }
