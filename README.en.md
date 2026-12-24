# Sanguosha.NET · 群雄逐鹿

[简体中文](README.md) · [Developer quickstart](docs/GETTING_STARTED.md) · [Documentation](docs/README.md) · [Contributing](CONTRIBUTING.md)

[![CI](https://github.com/xincheng213618/sanguosha-dotnet/actions/workflows/ci.yml/badge.svg)](https://github.com/xincheng213618/sanguosha-dotnet/actions/workflows/ci.yml)

**A browser card game with a C# / .NET 8 rules engine and multiplayer host.** The React client uses PixiJS for battle animations. Each player receives a separate view of their seat.

This is an independent community implementation, without affiliation with or endorsement by the official game. Rules follow the editions documented for each mode and character. See [modes and rulesets](docs/MODES_AND_RULESETS.md), [activity coverage](docs/ACTIVITY_MODES.md), and [National War variants](docs/NATIONAL_WAR_EXPERIENCE.md). Much of the detailed game documentation is currently in Chinese.

## What you can build on

| Goal | Starting point |
| --- | --- |
| Play locally against AI | [Web client](docs/WEB_CLIENT.md) with identity, dual-general, 2v2, national war, activity, market and campaign modes |
| Host a session | [LAN rooms](docs/LAN_PROTOTYPE.md) for all 35 setups, including cooperative challenges and duels, with AI seats, reconnection and seat handoff |
| Connect another interface | Submit commands and display seat-specific snapshots using the [headless example](samples/CardGame.Headless/README.md) |
| Add characters and skills | Character manifests, skill JSON and compiled runtime modules. [Character registration](docs/CHARACTER_MODULES.md#内容声明) |
| Study resolution and replay | Command validation, nested resolution frames, atomic card movement, private player views and checkpoint replay; [architecture](docs/ARCHITECTURE.md) |
| Explore AI decisions | Existing rule queries and [SimpleAi.cs](src/CardGame.Core/SimpleAi.cs); [AI documentation](docs/TACTICAL_AI.md) |

Use the source checkout to run the game. The engine and room host target `net8.0`. The multiplayer host is intended for a trusted local network.

## Quick start

Install Git and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) selected by [global.json](global.json). The web launcher uses PowerShell 7, Node.js 22.12+ and npm.

```powershell
git clone https://github.com/xincheng213618/sanguosha-dotnet.git
Set-Location sanguosha-dotnet

# Run the web game locally. Press Ctrl+C to stop the server.
./tools/Start-Web.ps1

# Submit real commands, read player views, serialize and restore a checkpoint.
dotnet run --project .\samples\CardGame.Headless\CardGame.Headless.csproj
```

On Windows, [Play.cmd](Play.cmd) opens the browser client. The default listener is local to this computer. To host on a trusted local network, use `./tools/Start-Web.ps1 -Lan` and share the room invitation.

## Source map

| Component | Responsibility |
| --- | --- |
| [CardGame.Core](src/CardGame.Core) | Commands, legal choices, resolution, card zones, player snapshots, AI and replay |
| [CardGame.Web](src/CardGame.Web) | React controls, seat-specific decisions and PixiJS combat effects |
| [CardGame.Lan](src/CardGame.Lan) and [CardGame.Server](src/CardGame.Server) | Room authority, HTTP actions, per-seat WebSocket updates and static content |
| [CardGame.Presentation](src/CardGame.Presentation) | Public battle events, skill progress, advice and result summaries |
| [CardGame.Content.Standard](src/CardGame.Content.Standard) | Built-in content loading and registration |
| [Characters](src/Characters/README.md) | Character manifests, skill definitions and character-specific runtime modules |
| [Art inventory](docs/WEB_ART.md) | Project illustrations and shared card templates |
| [CardGame.Headless](samples/CardGame.Headless) | Small executable example of hosting Core independently |

For a player-facing interface, use `CreateSnapshot(viewerSeat)`. Resolution stacks and checkpoints are trusted host data and can include private state; do not expose them as player views. See the [mechanism contracts](docs/content/skill-composition/contracts/README.md) and [save/replay boundaries](docs/SAVE_AND_RESUME.md).

## Verification and contribution

Follow the [development gates](docs/DEVELOPMENT_GATES.md#verification-workflow) for local acceptance and diagnostics. CI runs the [smoke checks](tools/VerificationScopes.psd1) and the headless sample. See the [contribution guide](CONTRIBUTING.md) for issues, rule corrections and extensions.

## License and third-party material

Original software code, scripts and project-authored documentation are available under the [MIT License](LICENSE). Third-party images, audio, trademarks, scraped pages and quotations, including text embedded in source or content files, are outside that grant; see [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) for scope and source records. Core and the headless example can be used without the desktop assets.
