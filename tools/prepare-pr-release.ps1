# Prepare a version-only release commit on top of the exact merged PR.
# The caller tests/packages it before pushing the tag; main is never rewritten.
param(
    [Parameter(Mandatory)][ValidateRange(1, 2147483647)][int]$PullRequest,
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{40,64}$')][string]$MergeCommit
)
$ErrorActionPreference = 'Stop'

function Invoke-ReleaseGit([string[]]$Arguments) {
    $result = & git @Arguments
    if ($LASTEXITCODE -ne 0) { throw "git $($Arguments[0]) failed." }
    return $result
}

Invoke-ReleaseGit @('fetch', 'origin', '--tags') | Out-Null
$tags = @(Invoke-ReleaseGit @('tag', '--list', 'v*') | Where-Object { $_ -match '^v(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$' })
$marker = "Delvionics-PR: $PullRequest"

# Reuse an already pushed release commit when retrying this merge.
foreach ($tag in $tags) {
    $message = @(Invoke-ReleaseGit @('show', '-s', '--format=%B', $tag))
    if ($message -contains $marker) {
        $parent = Invoke-ReleaseGit @('rev-parse', "$tag^1")
        if ($parent -ne $MergeCommit) { throw 'Existing PR release has a different merge commit.' }
        Invoke-ReleaseGit @('checkout', '--detach', $tag) | Out-Null
        return $tag
    }
}

# Release commits contain only a version change; compare their source parents.
# Otherwise an old untagged retry could receive a higher version than newer code.
foreach ($tag in $tags) {
    $message = @(Invoke-ReleaseGit @('show', '-s', '--format=%B', $tag))
    $source = if ($message -match '^Delvionics-PR: [1-9]\d*$') {
        Invoke-ReleaseGit @('rev-parse', "$tag^1")
    } else {
        Invoke-ReleaseGit @('rev-parse', "$tag^{commit}")
    }
    & git merge-base --is-ancestor $source $MergeCommit
    if ($LASTEXITCODE -eq 1) { throw "Merge $MergeCommit does not include release $tag. Refusing to allocate a newer version to stale source." }
    if ($LASTEXITCODE -ne 0) { throw 'Could not verify release source ancestry.' }
}

Invoke-ReleaseGit @('checkout', '--detach', $MergeCommit) | Out-Null
$propsPath = Join-Path $PWD 'Directory.Build.props'
$content = [IO.File]::ReadAllText($propsPath)
[xml]$props = $content
$current = [string]$props.Project.PropertyGroup.Version
if ($current -notmatch '^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$') { throw 'Expected a stable three-part Version.' }
$highest = [version]$current
foreach ($tag in $tags) {
    $candidate = [version]$tag.Substring(1)
    if ($candidate -gt $highest) { $highest = $candidate }
}
$next = '{0}.{1}.{2}' -f $highest.Major, $highest.Minor, ($highest.Build + 1)
$tag = "v$next"
$updated = $content.Replace("<Version>$current</Version>", "<Version>$next</Version>")
if ($updated -eq $content) { throw 'Could not update the Version element.' }
[IO.File]::WriteAllText($propsPath, $updated, [Text.UTF8Encoding]::new($false))
Invoke-ReleaseGit @('config', 'user.name', 'github-actions[bot]') | Out-Null
Invoke-ReleaseGit @('config', 'user.email', '41898282+github-actions[bot]@users.noreply.github.com') | Out-Null
Invoke-ReleaseGit @('add', 'Directory.Build.props') | Out-Null
Invoke-ReleaseGit @('commit', '-m', "Release $tag for PR #$PullRequest", '-m', $marker) | Out-Null
Invoke-ReleaseGit @('tag', $tag) | Out-Null
return $tag
