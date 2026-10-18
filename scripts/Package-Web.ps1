param([string]$Version='0.4.0-web')
$ErrorActionPreference='Stop'
if($Version -notmatch '^\d+\.\d+\.\d+-web$'){throw 'Invalid web version'}
$repoRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if(!(Test-Path -LiteralPath (Join-Path $repoRoot 'web/index.html'))){throw 'Run installed scripts/Package-Web.ps1, not the draft'}
$packageRoot=Join-Path $repoRoot "artifacts/packages/ScreenPrompt-$Version"
if(Test-Path -LiteralPath $packageRoot){throw "Package destination already exists: $packageRoot"}
[void][IO.Directory]::CreateDirectory($packageRoot)
function Copy-ProductFile([string]$relative){
  $source=Join-Path $repoRoot $relative
  $target=Join-Path $packageRoot $relative
  [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
  Copy-Item -LiteralPath $source -Destination $target
}
$webFiles=Get-ChildItem -LiteralPath (Join-Path $repoRoot 'web') -File -Recurse | Where-Object { $_.FullName -notmatch '[\\/]tests[\\/]' }
foreach($entry in $webFiles){
  if($entry.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Product symlink forbidden'}
  $relative=$entry.FullName.Substring($repoRoot.Length+1)
  if([IO.Path]::GetExtension($relative) -notin '.html','.css','.mjs'){throw "Unexpected product file: $relative"}
  Copy-ProductFile $relative
}
foreach($relative in @('scripts/Start-Web.ps1','scripts/Stop-Web.ps1','scripts/Serve-Web.mjs','docs/WEBBVERSION.md')){Copy-ProductFile $relative}
function Get-BytesHash([string]$path){
  $stream=[IO.File]::OpenRead($path);$hash=[Security.Cryptography.SHA256]::Create()
  try{([BitConverter]::ToString($hash.ComputeHash($stream))).Replace('-','')}finally{$hash.Dispose();$stream.Dispose()}
}
$files=@(Get-ChildItem -LiteralPath $packageRoot -File -Recurse | Sort-Object FullName | ForEach-Object {@{path=$_.FullName.Substring($packageRoot.Length+1).Replace('\','/');bytes=$_.Length;sha256=Get-BytesHash $_.FullName}})
$commit=(& git -C $repoRoot rev-parse HEAD).Trim()
$dirty=[bool](& git -C $repoRoot status --porcelain)
$manifest=@{version=$Version;sourceCommit=$commit;sourceDirty=$dirty;createdUtc=[DateTime]::UtcNow.ToString('o');files=$files}
$manifestPath=Join-Path $packageRoot 'manifest.json'
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $manifestPath -Encoding UTF8
$zipPath="$packageRoot.zip"
if(Test-Path -LiteralPath $zipPath){throw 'ZIP already exists'}
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($packageRoot,$zipPath,[IO.Compression.CompressionLevel]::Optimal,$false)
$extractRoot="$packageRoot-extracted"
if(Test-Path -LiteralPath $extractRoot){throw 'Extraction destination already exists'}
[IO.Compression.ZipFile]::ExtractToDirectory($zipPath,$extractRoot)
foreach($entry in $files){
  $target=Join-Path $extractRoot $entry.path
  if((Get-BytesHash $target) -ne $entry.sha256){throw "Extracted file mismatch: $($entry.path)"}
}
$receipt=@{version=$Version;sourceCommit=$commit;sourceDirty=$dirty;zip=$zipPath;zipBytes=(Get-Item -LiteralPath $zipPath).Length;zipSha256=Get-BytesHash $zipPath;manifestSha256=Get-BytesHash $manifestPath;fileCount=$files.Count;extractedRoot=$extractRoot;allExtractedFilesMatch=$true}
$receipt | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath "$packageRoot.receipt.json" -Encoding UTF8
$receipt | ConvertTo-Json -Compress
