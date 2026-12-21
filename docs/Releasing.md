# Building and releasing Delvionics

CI runs the full .NET test suite and Node script tests on Windows for pushes and pull requests, then packages a portable Windows build. Download the EXE, documentation ZIP and checksums from the portable-win-x64 workflow artifact (retained for seven days); versioned public downloads belong in GitHub Releases. GitHub Actions are pinned to commit IDs; Dependabot proposes weekly action and NuGet updates. NuGet lock files are committed and CI restores in locked mode. The single-file publish has its own `src/MJCS.Delvionics.Companion/packages.single.lock.json` because its runtime and bundler dependencies differ. After an intentional dependency change, refresh both with normal restore and `dotnet restore src/MJCS.Delvionics.Companion -p:DelvionicsSingleFile=true`, then review and commit the lock files.

## First-time repository setup

Push the source and workflow files to GitHub, choose the default branch, and enable Actions. Under Settings → Code security, enable private vulnerability reporting and Dependabot alerts. Protect the default branch with pull requests and the **Build and test / test** check. The security reporting link in SECURITY.md works only after private reporting is enabled. These repository settings are not changed by committing workflow files.

## Automatic releases after merging a PR

Every PR merged into `main`, including documentation changes, starts the **Publish Windows release** workflow through a push to `main`. The workflow asks GitHub for PRs associated with that exact commit and requires a merged PR whose base repository and branch match this repository's `main`. Direct pushes skip publication, and closing an unmerged PR does not trigger a release. Deleting the PR's source branch after merging is safe: checkout uses the immutable main commit SHA. This uses the normal push event, without needing a `pull_request_target` Actions policy exception on public repositories. Releases queue one at a time (up to 100 waiting runs) so merges do not compete for the same version.

The workflow checks out the exact merged commit and increments the patch component of the highest stable version found in Git tags or `Directory.Build.props`, for example `0.1.0` → `0.1.1`. It creates a version-only commit above that merge and updates `Directory.Build.props` there. This commit is stored in the release tag, not pushed to `main`, so branch protection does not need a bot bypass. The version on `main` remains a development baseline; release tags, binaries and packaged source contain the actual release version. `PackageVersion` stays at `0.1.0` independently, preserving project-reference dependency ranges in both committed NuGet lock graphs while assembly and application versions advance. CI verifies both locked restores with a bumped application version and checks that no lock files change.

The workflow restores locked dependencies, runs the full test suite and packages the versioned build before pushing its tag. It then creates a draft release, uploads the EXE, documentation ZIP and checksums, and publishes it. It publishes in the same workflow because tag pushes made with `GITHUB_TOKEN` do not start another Actions run. It needs `contents: write` for tags and releases; no personal access token is required. Repository tag rules must allow the Actions bot to create `v*` tags.

Re-run a failed workflow from Actions. If its tag already exists, it reuses that version and commit. Existing drafts resume asset upload; already published releases are left untouched. If no tag exists, the merge must include the source of every stable release tag; retrying an older merge after a newer one was tagged fails before allocating a version. Its changes are already included in the newer merge, so use a new PR for any further changes. Tests or packaging failures prevent tag creation. Upload failures leave an unpublished draft. Review release notes and required third-party terms before merging, and validate live game compatibility separately: automated tests use fixtures. Verify the public release and attachments after the run finishes. Do not overwrite published assets.

## Manual version tags

1. Set `Version` in `Directory.Build.props` (initially `0.1.0`) and update release notes. Keep stable tags in `vMAJOR.MINOR.PATCH` format.
2. Run `dotnet restore MJCS.Delvionics.slnx --locked-mode` and `dotnet test MJCS.Delvionics.slnx -c Release --no-restore`. Validate live game compatibility separately; automated tests use fixtures.
3. Run `pwsh tools/package-release.ps1` to produce the portable EXE, documentation ZIP and `SHA256SUMS.txt` in `artifacts/release`. Builds exclude local LAN settings, game installation paths, pairing identities and credentials.
4. Commit the release version, then create and push the matching tag (for example, `git tag v0.1.0` followed by `git push origin v0.1.0`). The release workflow tests and packages that exact tag, uploads the Windows EXE, documentation ZIP and checksums to a draft, then automatically publishes it as the latest GitHub Release after every upload succeeds. Failed tests or packaging prevent release creation; failed uploads leave an unpublished draft. A manual workflow run must also select a version tag. Major and minor releases can use this path; automatic PR releases will increment the highest stable version afterward.
5. Before pushing the tag, test a clean installation and upgrade and review release notes and required third-party terms: a successful tagged build publishes automatically. After the workflow finishes, verify the public release and its attachments. Do not overwrite already published version assets; issue a new patch version.

The bare EXE embeds the MIT license, third-party notices and existing dependency license texts in **Settings → Licences and notices**. The ZIP also carries those texts and setup documentation. Keep the original CIG terms with redistributed source and binaries. GitHub's automatic source archive does not contain the portable EXE.

## Signing and updates

Releases are unsigned until the maintainer obtains an Authenticode code-signing identity. Do not commit signing keys. If signing is introduced, sign the EXE in a protected release job **before** ZIP creation and checksum generation, verify the signature, and then upload the assets. Checksums are integrity checks, not proof of publisher identity.

The tray offers manual update checks and opt-in daily checks against the fixed MJCSStudios/Delvionics GitHub release endpoint. Automatic checks default to off. They display a stable release link; users choose when to download and replace the EXE. No GitHub token or telemetry is sent. Failures leave the dashboard running. Quit the tray before replacement, keep the same installation path, and retain the old EXE for rollback. Per-user settings, CA identity and remembered devices are independent of the installed EXE.

An automatic replacement updater is deferred until releases have publisher authentication, tested rollback and a separate replacement process. No automatic installer is shipped in this version.

## Refresh documentation mockups

Install the optional `playwright-core` dependency described in the README, set `DELVIONICS_SCREENSHOTS` to the absolute `docs/images` path, and run `dotnet test test/MJCS.Delvionics.Tests/MJCS.Delvionics.Tests.csproj -c Release --filter FullyQualifiedName~DocumentationTests`. Clear that environment variable afterward. The fixture renders a phone, tablet and Windows tray from simulated data with a reserved example address and no usable pairing code. Review all generated images before committing them.
