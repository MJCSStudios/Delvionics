# Build one self-contained exe for 64-bit Windows. Recipients do not need .NET or any other files.
# Usage from the repository root:  pwsh tools/publish-single.ps1
# Local settings (lan.json, game-path.txt) are deliberately left out. The running copy in artifacts\pc is not touched.
# -Output  write to another folder instead of artifacts\single.
param([string]$Output)
$ErrorActionPreference = 'Stop'

$root = Split-Path $PSScriptRoot -Parent
$out = if ($Output) { [IO.Path]::GetFullPath($Output, $PWD.Path) } else { Join-Path $root 'artifacts\single' }
$name = 'MJCS.Delvionics.Companion.exe'
$target = Join-Path $out $name
# Windows locks a running exe. Check first so the build is not wasted.
if (Get-Process -Name ([IO.Path]::GetFileNameWithoutExtension($name)) -ErrorAction SilentlyContinue | Where-Object Path -eq $target) {
    throw "Delvionics is running from $out. Quit it from the tray, then run this again."
}
$staging = Join-Path ([IO.Path]::GetTempPath()) ('delvionics-single-' + [Guid]::NewGuid().ToString('N'))
try {
    dotnet publish (Join-Path $root 'src\MJCS.Delvionics.Companion') -c Release -o $staging -p:DelvionicsSingleFile=true -p:DebugType=none -p:RestoreLockedMode=true --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }
    # Anything else that is not a known optional file would be missing on the recipient's PC.
    $extra = Get-ChildItem $staging -Recurse -File -Include *.dll
    if ($extra) { throw "Not bundled into the exe: $($extra.Name -join ', ')" }
    New-Item -ItemType Directory -Force $out | Out-Null
    Copy-Item (Join-Path $staging $name) $out -Force
}
finally {
    $resolved = [IO.Path]::GetFullPath($staging)
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if (!$resolved.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -or
        [IO.Path]::GetFileName($resolved) -notlike 'delvionics-single-*') { throw 'Invalid staging cleanup path.' }
    if (Test-Path -LiteralPath $resolved) { Remove-Item -LiteralPath $resolved -Recurse -Force }
}
$file = Get-Item (Join-Path $out $name)
Write-Host ('Published {0} ({1:N0} MB)' -f $file.FullName, ($file.Length / 1MB))
Write-Host ('SHA-256 ' + (Get-FileHash $file.FullName).Hash)
