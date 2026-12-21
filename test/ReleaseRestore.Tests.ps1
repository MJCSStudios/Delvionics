# Verify that application version bumps do not invalidate either NuGet lock graph.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$originalLocation = $PWD.Path
$lockFiles = @('src/MJCS.Delvionics.Core/packages.lock.json', 'src/MJCS.Delvionics.Game/packages.lock.json',
    'src/MJCS.Delvionics.Companion/packages.lock.json', 'src/MJCS.Delvionics.Companion/packages.single.lock.json', 'test/MJCS.Delvionics.Tests/packages.lock.json')
$hashes = @{}
try {
    Set-Location $root
    foreach ($path in $lockFiles) { $hashes[$path] = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
    # Force a fresh graph evaluation without --force-evaluate, which disables locked mode.
    dotnet restore MJCS.Delvionics.slnx --locked-mode --force -p:Version=999.0.0 --nologo -v minimal
    if ($LASTEXITCODE -ne 0) { throw 'Versioned solution locked restore failed.' }
    dotnet restore src/MJCS.Delvionics.Companion --locked-mode --force -p:Version=999.0.0 -p:DelvionicsSingleFile=true --nologo -v minimal
    if ($LASTEXITCODE -ne 0) { throw 'Versioned single-file locked restore failed.' }
    foreach ($path in $lockFiles) {
        if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $hashes[$path]) {
            throw "Versioned restore modified $path."
        }
    }
    Write-Host 'Versioned solution and single-file locked restore checks passed.'
}
finally {
    # Leave normal-version assets for the following --no-restore build/test step.
    Set-Location $root
    try {
        dotnet restore MJCS.Delvionics.slnx --locked-mode --force --nologo -v minimal
        if ($LASTEXITCODE -ne 0) { throw 'Could not restore normal-version solution assets.' }
    }
    finally { Set-Location $originalLocation }
}
