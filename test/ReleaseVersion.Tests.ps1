# Run without external test modules: pwsh test/ReleaseVersion.Tests.ps1
$ErrorActionPreference = 'Stop'
$prepare = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../tools/prepare-pr-release.ps1'))
$fixture = Join-Path ([IO.Path]::GetTempPath()) ('delvionics-version-test-' + [Guid]::NewGuid().ToString('N'))
$originalLocation = $PWD.Path
function Test-Git([string[]]$Arguments) {
    $result = & git @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Fixture git $($Arguments[0]) failed." }
    return $result
}
function Assert-Equal($Actual, $Expected, [string]$Description) {
    if ($Actual -cne $Expected) { throw "$Description`: expected '$Expected', got '$Actual'." }
}
try {
    New-Item -ItemType Directory -Path $fixture | Out-Null
    $remote = Join-Path $fixture 'remote.git'
    Test-Git @('init', '--bare', $remote) | Out-Null
    $checkout = Join-Path $fixture 'checkout'
    Test-Git @('init', '-b', 'main', $checkout) | Out-Null
    Set-Location $checkout
    Test-Git @('config', 'user.name', 'Release fixture') | Out-Null
    Test-Git @('config', 'user.email', 'fixture@example.invalid') | Out-Null
    Test-Git @('remote', 'add', 'origin', $remote) | Out-Null
    [IO.File]::WriteAllText((Join-Path $checkout 'Directory.Build.props'), '<Project><PropertyGroup><Version>0.1.0</Version></PropertyGroup></Project>')
    Test-Git @('add', 'Directory.Build.props') | Out-Null
    Test-Git @('commit', '-m', 'Merged PR fixture') | Out-Null
    $merge = Test-Git @('rev-parse', 'HEAD')
    Test-Git @('push', 'origin', 'main') | Out-Null
    Assert-Equal (& $prepare -PullRequest 9 -MergeCommit $merge) 'v0.1.1' 'First release increments the baseline without existing tags'
    Test-Git @('checkout', 'main') | Out-Null
    Test-Git @('tag', 'v0.2.5') | Out-Null
    Test-Git @('tag', 'v99.0.0-preview') | Out-Null
    Test-Git @('push', 'origin', 'main', '--tags') | Out-Null

    $tag = & $prepare -PullRequest 10 -MergeCommit $merge
    Assert-Equal $tag 'v0.2.6' 'Version advances the highest stable tag, ignoring prereleases'
    Assert-Equal (Test-Git @('rev-parse', 'HEAD^1')) $merge 'Release parent is the exact merged PR'
    [xml]$props = Get-Content Directory.Build.props
    Assert-Equal ([string]$props.Project.PropertyGroup.Version) '0.2.6' 'Build version matches tag'
    Assert-Equal (Test-Git @('rev-parse', 'main')) $merge 'Main is unchanged'
    Assert-Equal ((Test-Git @('diff-tree', '--no-commit-id', '--name-only', '-r', 'HEAD')) -join ',') 'Directory.Build.props' 'Only the version file changes'
    Test-Git @('push', 'origin', "refs/tags/$tag") | Out-Null

    # A retry after the remote tag exists must reuse its version and commit.
    $releaseCommit = Test-Git @('rev-parse', 'HEAD')
    Test-Git @('checkout', '--detach', $merge) | Out-Null
    Assert-Equal (& $prepare -PullRequest 10 -MergeCommit $merge) $tag 'Retry reuses tag'
    Assert-Equal (Test-Git @('rev-parse', 'HEAD')) $releaseCommit 'Retry reuses release commit'

    Test-Git @('checkout', 'main') | Out-Null
    Test-Git @('commit', '--allow-empty', '-m', 'Second merged PR') | Out-Null
    $secondMerge = Test-Git @('rev-parse', 'HEAD')
    Assert-Equal (& $prepare -PullRequest 11 -MergeCommit $secondMerge) 'v0.2.7' 'Next PR gets next patch'
    Test-Git @('push', 'origin', 'refs/tags/v0.2.7') | Out-Null

    # Simulate PR A failing before its tag exists, then PR B publishing first.
    $beforeTags = (Test-Git @('tag', '--list')) -join ','
    $rejected = $false
    try { & $prepare -PullRequest 13 -MergeCommit $merge | Out-Null } catch {
        $rejected = $_.Exception.Message -like '*stale source*'
    }
    Assert-Equal $rejected $true 'An older untagged merge cannot receive a higher version'
    Assert-Equal ((Test-Git @('tag', '--list')) -join ',') $beforeTags 'Stale source rejection creates no tag'
    Assert-Equal (& $prepare -PullRequest 10 -MergeCommit $merge) 'v0.2.6' 'An older tagged retry still reuses its original version'

    $rejected = $false
    try { & $prepare -PullRequest 10 -MergeCommit $secondMerge | Out-Null } catch { $rejected = $true }
    Assert-Equal $rejected $true 'A PR cannot reuse a release with a different merge commit'

    Test-Git @('checkout', 'main') | Out-Null
    [IO.File]::WriteAllText((Join-Path $checkout 'Directory.Build.props'), '<Project><PropertyGroup><Version>invalid</Version></PropertyGroup></Project>')
    Test-Git @('add', 'Directory.Build.props') | Out-Null
    Test-Git @('commit', '-m', 'Invalid version fixture') | Out-Null
    $invalidMerge = Test-Git @('rev-parse', 'HEAD')
    $rejected = $false
    try { & $prepare -PullRequest 12 -MergeCommit $invalidMerge | Out-Null } catch { $rejected = $true }
    Assert-Equal $rejected $true 'Invalid baseline fails before creating a release'
    Write-Host 'Release version integration checks passed.'
}
finally {
    Set-Location $originalLocation
    # Verify the exact unique fixture remains inside the system temporary directory.
    $resolved = [IO.Path]::GetFullPath($fixture)
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    if (!$resolved.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -or
        [IO.Path]::GetFileName($resolved) -notlike 'delvionics-version-test-*') { throw 'Invalid fixture cleanup path.' }
    if (Test-Path -LiteralPath $resolved) { Remove-Item -LiteralPath $resolved -Recurse -Force }
}
