# Contributing to Delvionics

Thanks for helping improve Delvionics. Bug reports, documentation, accessibility fixes, tests and focused code changes are welcome. Delvionics is an independent, unofficial Star Citizen companion; it is not endorsed or supported by RSI or Cloud Imperium Games.

## Before starting

Search existing [issues](https://github.com/MJCSStudios/Delvionics/issues) and [pull requests](https://github.com/MJCSStudios/Delvionics/pulls) to avoid duplicate work. For a substantial feature, new dependency, protocol change or change to pairing, networking or stored data, open an issue to discuss the approach before investing in implementation. Small fixes can go straight to a pull request.

Use [SECURITY.md](SECURITY.md) for vulnerabilities and sensitive privacy reports. Do not disclose them in a public issue or pull request.

## Set up a development checkout

Use Windows, the .NET 10 SDK, PowerShell 7 and Node.js 24 (the version used by CI). The companion uses Windows Forms and ASP.NET Core MVC. An Android SDK, MAUI workload and Stream Deck are not needed. Automated tests use fixtures; Star Citizen is not required for them.

1. Fork this repository into your GitHub account.
2. Clone your fork and add this repository as `upstream`:

   ```powershell
   git clone https://github.com/YOUR-USERNAME/Delvionics.git
   cd Delvionics
   git remote add upstream https://github.com/MJCSStudios/Delvionics.git
   git fetch upstream
   git switch -c fix/describe-your-change upstream/main
   ```

3. Restore, build and test (the build runs locked npm restore and TypeScript compilation automatically):

   ```powershell
   dotnet restore MJCS.Delvionics.slnx --locked-mode
   dotnet build MJCS.Delvionics.slnx -c Release --no-restore
   dotnet test MJCS.Delvionics.slnx -c Release --no-restore --nologo -v minimal
   ```

See the [README](README.md) for running the companion and optional browser checks, [AGENTS.md](AGENTS.md) for the project map, and [release documentation](docs/Releasing.md) for packaging. Never point a test at another person's PC or game session.

## Code and documentation requirements

- Keep each pull request focused on one problem. Avoid unrelated formatting, generated output and dependency churn.
- Use explicit C# variable types whenever the type can be named. Follow the surrounding naming, formatting and architecture, and maintain XML documentation and useful comments for changed code.
- Keep dependencies lightweight. Explain why a new dependency is needed, review its license, and update applicable notices and lock files.
- Update user documentation when behavior, configuration or setup changes. Describe compatibility or migration effects for saved settings, devices and layouts.
- Preserve the local-network design: keep game credentials in the PC process, keep the game listener on loopback, and preserve pairing and authorization checks. Never cache credentials or private API responses in the service worker.
- Game actions must remain deliberate user actions. Do not add automated gameplay, macros or automatic retries of toggles. Confirm displayed state from telemetry; represent missing or stale readings as unavailable.
- Keep UI changes usable with keyboard navigation, accessible names, visible focus, larger text, contrast themes and reduced motion. See [Accessibility](docs/Accessibility.md).

## Validation requirements

Choose checks that demonstrate the changed behavior, including relevant failure cases. Add or update regression tests for behavior changes where practical; explain any coverage gap. Start with focused tests while developing, for example:

```powershell
dotnet test test/MJCS.Delvionics.Tests/MJCS.Delvionics.Tests.csproj -c Release --filter FullyQualifiedName~LayoutTests --nologo -v minimal
```

Replace the filter with the relevant test class. Run the full suite before submitting code changes. For publishing, dependency or packaging changes, also run:

```powershell
pwsh tools/package-release.ps1
```

For UI changes, include sanitized before/after screenshots and describe manual checks on the affected screen sizes, keyboard flow and text scaling. Run the optional browser checks described in the README when browser behavior is affected. State the OS, browser and relevant versions in your results.

Documentation-only changes need a check of wording, commands and relative links; they do not require a local build, test run, publish or companion restart. GitHub CI still runs under the current workflow.

Automated tests do not establish live game compatibility. If you tested against Star Citizen, state the game build and what you verified; otherwise say that live compatibility was not tested. Do not claim checks you did not run.

## Keep contributions safe to share

Review `git status` and `git diff --cached` before committing. Exclude local `lan.json`, `game-path.txt`, environment files, passphrases, pairing codes and links, cookies, device registries, certificates and private keys, personal addresses, unredacted logs, build artifacts and local assistant settings. Use the committed example configuration files and synthetic data for examples and screenshots. Ignore rules do not protect files already tracked by Git.

Only contribute material you have the right to share. Original project code is under the [MIT license](LICENSE); bundled CIG protocol material and generated code retain their separate terms. Preserve existing attribution and notices, do not add proprietary game assets, and review [third-party notices](THIRD_PARTY_NOTICES.md) when changing dependencies or integration material. Contributions remain subject to the applicable licenses.

AI-assisted contributions follow the same requirements. Review and understand everything you submit, verify references and behavior, and describe material limitations or unverified generated content.

## Open a pull request

1. Commit the focused change and push your branch to your fork.
2. Open a pull request with **base repository** `MJCSStudios/Delvionics` and **base branch** `main`. Use a draft while work or validation is incomplete.
3. Complete the pull request template: explain the problem, resulting behavior, related issue, validation and any risks or limitations. An issue link is helpful but is not mandatory for a small fix.
4. Respond to review comments and push follow-up commits to the same branch. Keep discussion constructive and explain decisions with evidence.
5. If `main` changes, merge `upstream/main` into your branch, resolve conflicts and rerun the relevant checks:

   ```powershell
   git fetch upstream
   git merge upstream/main
   git push origin HEAD
   ```

Fork workflow runs may need maintainer approval before they start. Do not work around this by requesting secrets, broader token permissions or disabled checks.

## Merge requirements

The active protection rule on `main` requires a pull request, a successful **GitHub Actions `test`** check (shown under **Build and test**), and a branch tested with the latest `main`. That job includes tests and portable packaging. Force pushes and deletion of `main` are blocked, and the rule has no bypass actors.

The rule currently requires **zero approving reviews**. This permits the maintainer to merge their own work; it does not give contributors merge permission or guarantee acceptance. Maintainers decide whether a contribution fits the project and is ready to merge. These written requirements guide review; only the configured GitHub rules are automatically enforced.

Do not create release tags or publish release assets as part of an ordinary contribution. Release tags can trigger automatic public releases; maintainers handle releases using the [release process](docs/Releasing.md).

## Coverage reporting

Run the complete C# suite with production coverage on Windows:

```powershell
dotnet test MJCS.Delvionics.slnx -c Release --collect "Code Coverage" --settings test/coverage.runsettings --results-directory TestResults
./tools/write-coverage-summary.ps1 -ResultsDirectory TestResults
```

The existing test SDK produces Cobertura XML without another collector package. The configuration includes the three production assemblies and excludes generated code. Results combine unit and integration tests; they do not measure JavaScript coverage or enable the opt-in browser suite. Desktop tests use isolated STA message loops, synthetic game/profile/HTTP boundaries, temporary settings, and unique instance names.

CI runs the same coverage collection, writes assembly and overall line/branch rates plus focused line coverage for the tray coordinator, credential dialogs, and game profile discovery to its job summary, and uploads the XML and Markdown summary with the `test-results` artifact. Coverage is reported without a percentage gate; assertions continue to determine test success.