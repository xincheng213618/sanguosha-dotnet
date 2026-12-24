# Development gates

Repository-wide requirements are in [AGENTS.md](../AGENTS.md). For SDK setup and public entry points, see the [developer quickstart](GETTING_STARTED.md).

## Formats and content

| Data | Version source | Change when |
| --- | --- | --- |
| Checkpoint | [GameCheckpoint.CurrentSchemaVersion](../src/CardGame.Core/Replay.cs) | The persisted structure changes in a way that needs versioned handling |
| Skill rules JSON | [SkillProgramCatalog.RulesSchemaVersion](../src/CardGame.Core/SkillPrograms.cs) | The rules JSON format changes incompatibly |
| Campaign save | [ShanheCampaignSaveFile.CurrentFormatVersion](../src/CardGame.Lan/Shanhe/ShanheCampaignSaveStore.cs) | The outer campaign format changes |
| Content package | The package's `CurrentVersion` | An intentional content release batch |
| AI decisions | [AiDecisionPolicy](../src/CardGame.Core/Replay.cs) | Replay needs to preserve decision-policy semantics |

- Content fingerprints distinguish ordinary character changes. Additive optional JSON nodes can keep the current schema. Batch incompatible retirements and derive versions from the owning code or shared fixtures. Use literals only when testing an intentionally incompatible format.
- Legacy skill JSON minimum-rules metadata is fingerprint-only. See the [skill format](content/skill-composition/RUNTIME.md) for embedded, external and presentation loading.
- For checkpoint validation, replay and host failure handling, see [save and resume](SAVE_AND_RESUME.md#checkpoint-与回放).

## Content development

Use the [character registration guide](CHARACTER_MODULES.md#内容声明) for paths and declarations. Rules that reuse existing capabilities rely on shared loader, registry and behavior coverage. Add focused checks for uncovered behavior or a regression. Cover actual continuation and recovery for new pending state. When changing a shared capability, cover its inputs, invalid contexts, resource consumption and affected [mechanism contracts](content/skill-composition/contracts/README.md).

For parallel content batches, assign independent generals and serialize shared integration and final verification. Compile and exercise each main flow early.

## Verification workflow

[tools/Test-Changed.ps1](../tools/Test-Changed.ps1) uses Windows, PowerShell 7, the SDK from [global.json](../global.json) and Python 3.10+ (standard library). The runner builds each selected scope once per invocation and reuses isolated outputs.

```powershell
# Routine gameplay acceptance after a gameplay batch
pwsh -File .\tools\Test-Changed.ps1 -CoreFilter 'Fixed-seed all-AI identity match and command replay'
# Targeted diagnosis
pwsh -File .\tools\Test-Changed.ps1 -CoreFilter 'program interaction '
# Target a browser regression against an isolated running server
Push-Location -LiteralPath .\src\CardGame.Web
try { npx playwright test tests/migration.spec.ts } finally { Pop-Location }
# Documentation-only changes
git diff --check
```

- Full verification is manual by [AGENTS.md](../AGENTS.md#verification). For documentation-only changes, review content, links and the intended diff. Skip game builds and tests.
- Find available filters in the [Core entry point](../tests/CardGame.Core.Tests/Program.cs) and [Web suites](../src/CardGame.Web/tests). A scope unions the given filters and runs each match once. Explicit empty filters and zero matches fail. Preserve the real failure count, exit code and build result in reports. Fix failures or establish whether they also occur on the base commit.
- The runner's no-filter default is the [CI smoke scope](../tools/VerificationScopes.psd1). Keep its test-process time near one second and measure build and runner overhead separately.
- [Inspect-SkillProgram.ps1](../tools/Inspect-SkillProgram.ps1) diagnoses content loading. Use targeted Playwright tests against an isolated local service to check layout, input and seat-specific behavior. The [Web guide](WEB_CLIENT.md) explains how to choose the server and output directory.
- Before committing, run `git diff --check` and inspect the staged scope.

## Test maintenance

- During merges, preserve intentional test pruning and carry over only checks for uncovered behavior or regressions. Remove obsolete registrations, methods and unused fixtures together. Keep test pruning separate from large refactors.
- Preserve command validation, privacy, card movement, checkpoint, replay, content fingerprints and supported data. When removing helpers, check attribute discovery, reflection, extension methods and partial-class references as well as ordinary calls.

## Temporary files and cleanup

The runner defaults to the stable per-repository `%TEMP%\CardGame-TestChanged-<repository-hash>` directory and lock. It registers `bin`, `obj` and `renders` in [cleanup_queue.json](../tools/cleanup_queue.json), while `summary.json` and logs stay in the output directory. Registration failure reports the retained path and fails the run.

### Outputs and authorization

- Keep disposable logs, screenshots, source snapshots, recovery archives and verification outputs and their temporary paths outside version control. Use the ignored `.artifacts/benchmarks/` directory when a repository-local location is needed.
- Reuse compatible outputs and checkouts. Record exact paths and ownership for temporary copies, archives, worktrees and isolated outputs. Release or publish outputs, installers and distribution packages require an explicit request.

### Ownership and cleanup

1. Identify this task's disposable outputs after inspection, including any explicit `-ArtifactsPath`. Preserve requested outputs, deliverables, necessary diagnostic evidence and recovery backups. Queue registration does not free space.
2. Before recursive deletion, resolve the exact target and confirm it is strictly inside the intended output root. Check ownership, reject linked paths and stop or wait for this task's own consumers. Respect locks. On Windows use PowerShell cmdlets with `-LiteralPath`. Leave other tasks' outputs and shared caches alone.
3. Clean known task-owned files after use, including on failure or when resuming. Use `try/finally` where practical and verify removal before reporting completion.

### Retained outputs and the queue

If policy, permissions, locks or necessary evidence prevent cleanup, register the exact retained directory with `python -B tools/cleanup_temp.py --add <absolute-directory> --root <verified-temporary-or-output-root> --reason <reason>`. Include `--lock-root <artifacts-root>` for verification outputs and report the retained path and reason. Never retry a policy rejection through another script, tool or stage.

Inspect the queue with `python -B tools/cleanup_temp.py --list` or `--dry-run`. Remove only records for this task after successful cleanup or verified absence. Leave unrelated entries and failures for manual retry through [clean.cmd](../clean.cmd) or the cleanup script. Cleanup tests may mock deletion and must preserve real queued directories.
