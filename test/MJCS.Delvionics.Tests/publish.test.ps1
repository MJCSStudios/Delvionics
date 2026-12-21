# Failure-path checks use an isolated fake project and never invoke dotnet or a running companion.
param([Parameter(Mandatory)][string]$PublishScript)
$ErrorActionPreference = 'Stop'
$fixture = Join-Path ([IO.Path]::GetTempPath()) ('delvionics-publish-test-' + [Guid]::NewGuid().ToString('N'))
$global:publishFixture = @{}
$global:publishFixture.Out = Join-Path $fixture 'artifacts/pc'
$global:publishFixture.FailRestore = $false
$global:publishFixture.RetainedBackup = $null
New-Item -ItemType Directory -Force (Join-Path $fixture 'tools'), (Join-Path $fixture 'src/MJCS.Delvionics.Companion'), $global:publishFixture.Out | Out-Null
Microsoft.PowerShell.Management\Copy-Item -LiteralPath $PublishScript -Destination (Join-Path $fixture 'tools/publish-pc.ps1')

function Get-Process { [CmdletBinding()] param([string]$Name) @() }
function dotnet {
    $global:publishFixture.PublisherCalled = $true
    [IO.File]::WriteAllText((Join-Path $global:publishFixture.Out 'lan.json'), 'overwritten LAN fixture')
    [IO.File]::WriteAllText((Join-Path $global:publishFixture.Out 'game-path.txt'), 'overwritten path fixture')
    $global:LASTEXITCODE = 1
}
function Copy-Item {
    param([string]$LiteralPath, [string]$Destination, [switch]$Force)
    $parent = Split-Path $LiteralPath -Parent
    if ($global:publishFixture.FailRestore -and (Split-Path $parent -Leaf) -like 'delvionics-settings-*') {
        $global:publishFixture.RetainedBackup = $parent
        throw 'Simulated settings restoration failure.'
    }
    Microsoft.PowerShell.Management\Copy-Item @PSBoundParameters
}

try {
    foreach ($failure in $false, $true) {
        $global:publishFixture.FailRestore = $failure
        [IO.File]::WriteAllText((Join-Path $global:publishFixture.Out 'lan.json'), 'original LAN fixture')
        [IO.File]::WriteAllText((Join-Path $global:publishFixture.Out 'game-path.txt'), 'original path fixture')
        $global:publishFixture.PublisherCalled = $false
        $failed = $false
        try { & (Join-Path $fixture 'tools/publish-pc.ps1') -NoStart }
        catch { $failed = $true }
        if (!$global:publishFixture.PublisherCalled) { throw 'The isolated publisher stub was not invoked.' }
        if (!$failed) { throw 'The failed publisher must report failure.' }
        $source = if ($failure) { $global:publishFixture.RetainedBackup } else { $global:publishFixture.Out }
        if (!$source -or !(Test-Path -LiteralPath $source)) { throw 'Settings backup was lost.' }
        if ([IO.File]::ReadAllText((Join-Path $source 'lan.json')) -ne 'original LAN fixture' -or
            [IO.File]::ReadAllText((Join-Path $source 'game-path.txt')) -ne 'original path fixture') {
            throw 'Original settings were not preserved.'
        }
    }
    Write-Output 'Publish failure restores settings; restoration failure preserves the backup.'
}
finally {
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    foreach ($target in $fixture, $global:publishFixture.RetainedBackup) {
        if (!$target) { continue }
        $resolved = [IO.Path]::GetFullPath($target)
        if (!$resolved.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -or
            [IO.Path]::GetFileName($resolved) -notmatch '^delvionics-(publish-test|settings)-[0-9a-f]+$') {
            throw 'Invalid fixture cleanup target.'
        }
        if (Test-Path -LiteralPath $resolved) { Remove-Item -LiteralPath $resolved -Recurse -Force }
    }
}
