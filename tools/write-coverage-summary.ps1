# Publish production C# coverage to the console, an artifact, and the GitHub job summary.
param([string]$ResultsDirectory = 'TestResults')
$ErrorActionPreference = 'Stop'
# The TRX logger also copies collector attachments into its In/ directory.
# Collapse byte-identical copies so a single test run is never counted twice.
$reports = @(Get-ChildItem -LiteralPath $ResultsDirectory -Filter '*.cobertura.xml' -Recurse -File |
    Group-Object { (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash } |
    ForEach-Object { $_.Group[0] })
if ($reports.Count -ne 1) { throw "Expected one production coverage report; found $($reports.Count)." }
[xml]$report = Get-Content -LiteralPath $reports[0].FullName -Raw
$culture = [Globalization.CultureInfo]::InvariantCulture
function Percent([string]$rate) { ([double]::Parse($rate, $culture)).ToString('P1', $culture) }
$lines = @(
    '## C# coverage',
    '',
    'Production assemblies only; generated code is excluded. Includes unit and integration tests.',
    '',
    '| Assembly | Line coverage | Branch coverage |',
    '| --- | ---: | ---: |'
)
foreach ($package in $report.coverage.packages.package) {
    $lines += "| $($package.name) | $(Percent $package.'line-rate') | $(Percent $package.'branch-rate') |"
}
$lines += "| **Overall** | **$(Percent $report.coverage.'line-rate')** | **$(Percent $report.coverage.'branch-rate')** |"
$lines += ''
$lines += '### Focused line coverage'
$lines += ''
$lines += '| Source file | Covered lines | Line coverage |'
$lines += '| --- | ---: | ---: |'
foreach ($file in 'TrayApplication.cs', 'PassphraseForm.cs', 'RenameForm.cs', 'GameProfile.cs') {
    $sourceLines = @{}
    foreach ($class in $report.coverage.packages.package.classes.class) {
        if ([IO.Path]::GetFileName([string]$class.filename) -ne $file) { continue }
        foreach ($line in $class.lines.line) {
            $number = [int]$line.number
            $sourceLines[$number] = $sourceLines[$number] -or [int]$line.hits -gt 0
        }
    }
    if ($sourceLines.Count -eq 0) { throw "No instrumented lines found for $file." }
    $covered = @($sourceLines.Values | Where-Object { $_ }).Count
    $rate = ([double]$covered / $sourceLines.Count).ToString('P1', $culture)
    $lines += "| $file | $covered / $($sourceLines.Count) | $rate |"
}
$lines += ''
$lines += "Covered $($report.coverage.'lines-covered') of $($report.coverage.'lines-valid') instrumented lines. JavaScript and opt-in browser coverage are not included."
$summary = $lines -join [Environment]::NewLine
$summary
$summary | Set-Content -LiteralPath (Join-Path $ResultsDirectory 'coverage-summary.md') -Encoding utf8
if ($env:GITHUB_STEP_SUMMARY) { $summary | Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Encoding utf8 }