# Delvionics agent instructions

## Project
- .NET 10 ASP.NET Core MVC dashboard with a Windows Forms tray companion.
- Project namespaces: MJCS.Delvionics.Core, MJCS.Delvionics.Game, MJCS.Delvionics.Companion, and MJCS.Delvionics.Tests. Production code: src/. Tests: test/MJCS.Delvionics.Tests/.
- Use explicit C# variable types whenever the type can be named. Maintain XML documentation and useful inline comments for changed code. Keep dependencies lightweight.

## Keep context focused
- Start with the user's task and the project map below. Do not read the entire repository, README, all docs, or all tests at session startup.
- Find paths with `rg --files <relevant-directory>` and symbols with `rg -n <pattern> <specific-paths>`. Then read only relevant methods or bounded line ranges. Expand to callers, contracts, and tests when needed for correctness.
- Exclude bin/, obj/, artifacts/, node_modules/, .vs/, .git/, coverage/, TestResults/, and logs from normal searches and reads. These contain generated or duplicated content. Inspect them only when needed to diagnose a specific build, deployment, or test issue.
- Do not load licence bundles, design assets, protocol schemas, historical handoffs, binaries, or screenshots unless relevant to the task. Read protocol definitions when changing the game integration contract.
- Avoid repository-wide recursive listings and unbounded search output. Narrow noisy searches before continuing. Do not repeat reads unless files changed, context was lost, or another detail is needed.
- These rules guide investigation; they must not hide relevant code or prevent necessary validation. Ignore files are search conveniences, not access controls or guaranteed context exclusions.

## Validation and output
- Run the checks required by the change. Start with relevant tests; run the full suite for shared behavior, integration changes, or final validation when warranted. Do not skip necessary checks to save tokens.
- Prefer concise build/test output. On failure inspect the relevant errors or a bounded section of the log. Avoid pasting successful logs or full generated files into chat.
- Do not rebuild, publish, restart the companion, or run tests for documentation-only changes. Do not republish merely to answer a question.
- Keep progress and final reports concise: outcome, meaningful verification, and any remaining limitation. Do not repeat the plan or quote large code blocks already in files.
- Delegate only when authorized and useful for independent work. Give agents focused paths and tasks to avoid duplicate investigation.
- For a handoff, record only current state, changed paths, validation, and outstanding work. Historical chat transcripts are not required startup reading.

## Task map (open only relevant entries)
| Task | Start here | Relevant tests/docs |
| --- | --- | --- |
| Tray window, tabs, colors | src/MJCS.Delvionics.Companion/Tray/StatusForm.cs, Theme.cs, Controls/, DesktopCard.cs, Draw.cs | TrayTests.cs, DesktopTests.cs; docs/Companion.md |
| Tray lifecycle and startup | src/MJCS.Delvionics.Companion/Tray/TrayApplication.cs, src/MJCS.Delvionics.Companion/Hosting/StartupRegistration.cs, Hosting/SingleInstance.cs | TrayTests.cs, DesktopTests.cs |
| Dashboard visuals and telemetry display | src/MJCS.Delvionics.Companion/Views/Deck/Index.cshtml, wwwroot/deck.css, Client/render.ts | DashboardTests.cs; docs/App.md |
| Layout starters, widgets, drag/drop | src/MJCS.Delvionics.Companion/Client/widgets.ts, layouts.ts, editor.ts and corresponding wwwroot CSS | LayoutTests.cs; docs/Layouts.md |
| Layout persistence and paired devices | src/MJCS.Delvionics.Companion/Layouts/LayoutEndpoints.cs, Devices/DeviceStore.cs, Devices/DeviceEndpoints.cs | LayoutTests.cs, DeviceStoreTests.cs; docs/Devices.md |
| Pairing and QR | src/MJCS.Delvionics.Companion/Pairing/PairingPin.cs, PairingSession.cs, PairingLink.cs, PairingQr.cs | PairingPinTests.cs, PairingQrTests.cs |
| Browser connection and PWA | src/MJCS.Delvionics.Companion/Client/connection.ts, app.ts, sw.ts, wwwroot/manifest.webmanifest | PwaTests.cs, Scripts/pwa.test.cts, Scripts/browser.cts; docs/App.md |
| Game connection, actions, telemetry | src/MJCS.Delvionics.Game/GameClient.cs, TelemetryMapper.cs, src/MJCS.Delvionics.Core/, src/MJCS.Delvionics.Companion/GameIntegration/GameRelay.cs, GameProfile.cs | GameTests.cs, StateStreamTests.cs; docs/Game.md |
| Hosting, network, HTTPS | src/MJCS.Delvionics.Companion/Hosting/CompanionHost.cs, Hosting/CompanionOptions.cs, Networking/LanSettings.cs, Networking/TlsIdentity.cs, Networking/LocalAuthority.cs, Networking/FirewallAccess.cs | CompanionTests.cs, LanSettingsTests.cs, TlsTests.cs, AuthorityTests.cs, FirewallTests.cs |
| Publishing | tools/publish-single.ps1, tools/publish-pc.ps1, src/MJCS.Delvionics.Companion/MJCS.Delvionics.Companion.csproj | PortableTests.cs; README build section |

Companion paths following the first fully qualified path are relative to src/MJCS.Delvionics.Companion/ unless they are in the same feature folder. Paths in the tests column are relative to test/MJCS.Delvionics.Tests/. Browser sources are in Client/; generated wwwroot JavaScript and test .cjs files must not be edited. Shared contracts are in Client/*.d.ts; build integration is in TypeScript.targets and root tsconfig files; tray helper names are in src/MJCS.Delvionics.Companion/Tray/.

## Commands
- Focused tests: `dotnet test test/MJCS.Delvionics.Tests/MJCS.Delvionics.Tests.csproj -c Release --filter FullyQualifiedName~LayoutTests --nologo -v minimal` (replace the filter for the task).
- Full suite: `dotnet test MJCS.Delvionics.slnx -c Release --nologo -v minimal`.
- Use `--no-restore` only when dependencies are already restored and unchanged.