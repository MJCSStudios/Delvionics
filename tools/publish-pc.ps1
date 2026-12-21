# Quit the running Delvionics, publish to artifacts\pc keeping local settings, then start it again.
# Usage from the repository root:  pwsh tools/publish-pc.ps1 [-NoStart] [-Show]
# -NoStart  publish only.  -Show  open the window after starting instead of starting hidden in the tray.
param([switch]$NoStart, [switch]$Show)
$ErrorActionPreference = 'Stop'

$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root 'artifacts\pc'
$exe = Join-Path $out 'MJCS.Delvionics.Companion.exe'
$name = 'MJCS.Delvionics.Companion'

$running = @(Get-Process -Name $name -ErrorAction SilentlyContinue)
if ($running.Count -gt 0) {
    Write-Host "Asking Delvionics to quit ($($running.Id -join ', '))..."
    # Current builds quit cleanly on --quit. Older builds ignore it and are stopped after a grace period.
    if (Test-Path $exe) { Start-Process $exe -ArgumentList '--quit' -WindowStyle Hidden -Wait | Out-Null }
    $running | Wait-Process -Timeout 15 -ErrorAction SilentlyContinue
    $left = @(Get-Process -Name $name -ErrorAction SilentlyContinue)
    if ($left.Count -gt 0) {
        Write-Host 'Still running after 15 seconds. Stopping it.'
        $left | Stop-Process -Force
        $left | Wait-Process -Timeout 10 -ErrorAction SilentlyContinue
    }
}

# dotnet publish overwrites these with the copies in src/MJCS.Delvionics.Companion. Keep the operator's versions.
$keep = Join-Path ([IO.Path]::GetTempPath()) ("delvionics-settings-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $keep | Out-Null
$publishStarted = $false
try {
    foreach ($file in 'lan.json', 'game-path.txt') {
        $source = Join-Path $out $file
        if (Test-Path -LiteralPath $source) { Copy-Item -LiteralPath $source -Destination $keep }
    }
    $publishStarted = $true
    dotnet publish (Join-Path $root 'src\MJCS.Delvionics.Companion') -c Release -o $out --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }
}
finally {
    if ($publishStarted) {
        try {
            foreach ($saved in Get-ChildItem -LiteralPath $keep -File) {
                Copy-Item -LiteralPath $saved.FullName -Destination $out -Force
            }
        }
        catch {
            Write-Warning "Could not restore local settings. Recovery copies are retained at $keep"
            throw
        }
    }
    $resolved = [IO.Path]::GetFullPath($keep)
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if (!$resolved.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -or
        [IO.Path]::GetFileName($resolved) -notlike 'delvionics-settings-*') { throw 'Invalid backup cleanup path.' }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}

Copy-Item (Join-Path $root 'README.md') $out -Force
New-Item -ItemType Directory -Force (Join-Path $out 'docs') | Out-Null
foreach ($doc in 'App.md', 'Layouts.md', 'Companion.md', 'Devices.md', 'Game.md') {
    Copy-Item (Join-Path $root "docs\$doc") (Join-Path $out 'docs') -Force
}
Write-Host "Published to $out"

if (-not $NoStart) {
    $arguments = if ($Show) { @() } else { @('--hidden') }
    if ($arguments.Count) { Start-Process $exe -ArgumentList $arguments -WorkingDirectory $out -WindowStyle Hidden }
    else { Start-Process $exe -WorkingDirectory $out -WindowStyle Hidden }
    Write-Host ('Started Delvionics' + $(if ($Show) { '.' } else { ' in the notification area.' }))
}