param([ValidateSet('capture', 'review', 'release')][string]$Suite = 'release', [string]$WebRoot)
$ErrorActionPreference = 'Stop'
$repoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$unitFiles = @(Get-ChildItem -LiteralPath (Join-Path $repoRoot 'web/tests') -Filter '*.test.mjs' -File | ForEach-Object { $_.FullName })
& node --test @unitFiles
if ($LASTEXITCODE -ne 0) { throw 'Webbens enhetstester misslyckades.' }
$testScript = Join-Path $repoRoot 'web\tests\browser-proof.mjs'
if (-not (Test-Path -LiteralPath $testScript)) { throw 'Browserprovet saknas.' }
$arguments = @($testScript, '--suite', $Suite)
if ($WebRoot) { $arguments += @('--web-root', $WebRoot) }
& node @arguments
if ($LASTEXITCODE -ne 0) { throw "Webbverifieringen misslyckades: $Suite ($LASTEXITCODE)." }
