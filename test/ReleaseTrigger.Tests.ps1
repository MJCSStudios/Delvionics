# Test merge selection without GitHub access or a source branch checkout.
$ErrorActionPreference = 'Stop'
$selector = Join-Path $PSScriptRoot '../tools/select-release-pr.ps1'
$repository = 'MJCSStudios/Delvionics'
$commit = 'a' * 40
function New-ReleasePullRequest([string]$Sha = $commit, [string]$Branch = 'main',
    [string]$Repo = $repository, [object]$MergedAt = '2026-12-21T00:00:00Z', [int]$Number = 10) {
    return [pscustomobject]@{
        number = $Number
        merged_at = $MergedAt
        merge_commit_sha = $Sha
        base = @{ ref = $Branch; repo = @{ full_name = $Repo } }
    }
}
function Assert-Selection([object[]]$PullRequests, [int]$Expected, [string]$Description) {
    $actual = & $selector -PullRequests $PullRequests -Repository $repository -Commit $commit
    if ($actual -ne $Expected) { throw "$Description`: expected $Expected, got $actual." }
}
Assert-Selection @() 0 'A direct push does not release'
Assert-Selection @((New-ReleasePullRequest)) 10 'An exact merged PR releases without its head branch'
Assert-Selection @((New-ReleasePullRequest -MergedAt $null)) 0 'An unmerged PR does not release'
Assert-Selection @((New-ReleasePullRequest -Branch 'develop')) 0 'A merge to another branch does not release'
Assert-Selection @((New-ReleasePullRequest -Repo 'someone/Delvionics')) 0 'A merge to another repository does not release'
Assert-Selection @((New-ReleasePullRequest -Sha ('b' * 40))) 0 'A different merge commit does not release'
Assert-Selection @((New-ReleasePullRequest -MergedAt $null), (New-ReleasePullRequest)) 10 'Unmerged associations are ignored'
$rejected = $false
try {
    & $selector -PullRequests @((New-ReleasePullRequest), (New-ReleasePullRequest -Number 11)) -Repository $repository -Commit $commit | Out-Null
} catch { $rejected = $true }
if (!$rejected) { throw 'Ambiguous merge associations must fail closed.' }
Write-Host 'Release trigger selection checks passed.'
