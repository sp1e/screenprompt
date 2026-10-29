param([Parameter(Mandatory)][string]$Sp1eRoot, [switch]$Check)
# Kopierar webbens tio produktfiler till <sp1e.se>/screenprompt/ med LF-radslut.
# -Check skriver inget; skriptet avslutar med exitkod 1 om kopian skiljer sig från källan.
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$source = Join-Path $repoRoot 'web'
$target = Join-Path ([IO.Path]::GetFullPath($Sp1eRoot)) 'screenprompt'
if (-not (Test-Path -LiteralPath (Join-Path $Sp1eRoot 'functions/_middleware.ts'))) { throw "Ingen sp1e.se-checkout: $Sp1eRoot" }
$files = @('index.html', 'styles.css', 'app.mjs', 'lib/annotations.mjs', 'lib/capture.mjs', 'lib/domain.mjs', 'lib/export.mjs', 'lib/media.mjs', 'lib/storage.mjs', 'lib/zip.mjs')
$utf8 = New-Object Text.UTF8Encoding $false
$differs = @()
foreach ($relative in $files) {
  $from = Join-Path $source $relative
  $to = Join-Path $target $relative
  $text = [IO.File]::ReadAllText($from, $utf8).Replace("`r`n", "`n")
  if ($text -match '(href|src)="/(?!/)') { throw "Absolut URL i $relative; appen ligger under /screenprompt/." }
  $current = if (Test-Path -LiteralPath $to) { [IO.File]::ReadAllText($to, $utf8) } else { $null }
  if ($current -ceq $text) { continue }
  $differs += $relative
  if (-not $Check) {
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
    [IO.File]::WriteAllText($to, $text, $utf8)
  }
}
if ($Check) {
  if ($differs.Count) { Write-Output "Skiljer sig: $($differs -join ', ')"; exit 1 }
  Write-Output "sp1e.se/screenprompt stämmer med web/ ($($files.Count) filer)."
  return
}
Write-Output "Uppdaterade $($differs.Count) av $($files.Count) filer i $target."
