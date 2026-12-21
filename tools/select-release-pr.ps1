# Only an exact merge into this repository's main branch authorizes a release.
param(
    [Parameter(Mandatory)][AllowEmptyCollection()][object[]]$PullRequests,
    [Parameter(Mandatory)][string]$Repository,
    [Parameter(Mandatory)][string]$Commit
)
$ErrorActionPreference = 'Stop'
$merged = @($PullRequests | Where-Object {
    $_.merged_at -and $_.base.ref -ceq 'main' -and
    $_.base.repo.full_name -eq $Repository -and $_.merge_commit_sha -eq $Commit
})
if ($merged.Count -gt 1) { throw 'Multiple merged PRs matched the release commit.' }
if ($merged.Count -eq 0) { return 0 }
$number = [int]$merged[0].number
if ($number -lt 1) { throw 'Invalid merged PR number.' }
return $number
