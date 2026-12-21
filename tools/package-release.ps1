# Build public release assets without including the operator's configuration.
param([string]$Output)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
[xml]$props = Get-Content (Join-Path $root 'Directory.Build.props')
$version = [string]$props.Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Expected a stable three-part Version.' }
$out = if ($Output) { [IO.Path]::GetFullPath($Output, $PWD.Path) } else { Join-Path $root 'artifacts/release' }
if ((Test-Path $out) -and (Get-ChildItem -LiteralPath $out -Force | Select-Object -First 1)) {
    throw 'Release output must be empty. Choose a new -Output folder to preserve previous builds.'
}
$staging = Join-Path ([IO.Path]::GetTempPath()) ('delvionics-release-' + [Guid]::NewGuid().ToString('N'))
try {
    $bundle = Join-Path $staging "Delvionics-$version-win-x64"
    & (Join-Path $PSScriptRoot 'publish-single.ps1') -Output $bundle
    foreach ($file in 'LICENSE', 'THIRD_PARTY_NOTICES.md', 'README.md', 'SECURITY.md') {
        Copy-Item -LiteralPath (Join-Path $root $file) -Destination $bundle
    }
    Copy-Item -LiteralPath (Join-Path $root 'docs') -Destination $bundle -Recurse
    # Internal handoffs and screenshots are source documentation, not release assets.
    Get-ChildItem (Join-Path $bundle 'docs') -File -Filter '*Handoff*' | Remove-Item
    foreach ($relative in 'src/MJCS.Delvionics.Game/Protocol', 'src/MJCS.Delvionics.Companion/Licenses') {
        $destination = Join-Path $bundle $relative
        New-Item -ItemType Directory -Force $destination | Out-Null
        if ($relative -eq 'src/MJCS.Delvionics.Game/Protocol') {
            foreach ($file in 'LICENSE', 'NOTICE', 'ORIGIN.txt') {
                Copy-Item -LiteralPath (Join-Path $root "$relative/$file") -Destination $destination
            }
        } else {
            Get-ChildItem (Join-Path $root $relative) -File | Copy-Item -Destination $destination
        }
    }
    Copy-Item -LiteralPath (Join-Path $root 'src/MJCS.Delvionics.Companion/QRCoder-LICENSE.txt') -Destination (Join-Path $bundle 'src/MJCS.Delvionics.Companion')
    $private = @(Get-ChildItem $bundle -File -Recurse | Where-Object {
        $_.Name -in 'lan.json', 'game-path.txt', 'devices.json', 'updates.json' -or
        $_.Extension -in '.dpapi', '.pfx', '.pem', '.key' -or $_.Name -like '.env*'
    })
    if ($private.Count) { throw 'Local configuration or identity files found in release package.' }
    New-Item -ItemType Directory -Force $out | Out-Null
    $exe = Join-Path $out 'MJCS.Delvionics.Companion.exe'
    Copy-Item -LiteralPath (Join-Path $bundle 'MJCS.Delvionics.Companion.exe') -Destination $exe
    $zip = Join-Path $out "Delvionics-$version-win-x64.zip"
    Compress-Archive -LiteralPath $bundle -DestinationPath $zip
    $checksums = foreach ($file in $exe, $zip) {
        '{0}  {1}' -f (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant(), [IO.Path]::GetFileName($file)
    }
    [IO.File]::WriteAllLines((Join-Path $out 'SHA256SUMS.txt'), $checksums, [Text.UTF8Encoding]::new($false))
    Write-Host "Release assets: $out"
}
finally {
    # Only delete the unique temporary staging directory created by this invocation.
    $resolved = [IO.Path]::GetFullPath($staging)
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if (!$resolved.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -or
        [IO.Path]::GetFileName($resolved) -notlike 'delvionics-release-*') { throw 'Invalid staging cleanup path.' }
    if (Test-Path -LiteralPath $resolved) { Remove-Item -LiteralPath $resolved -Recurse -Force }
}
