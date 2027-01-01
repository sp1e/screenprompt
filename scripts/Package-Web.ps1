param([string]$Version='1.0.0-web', [switch]$Preflight)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'Support.ps1')
if($Version -notmatch '^\d+\.\d+\.\d+-web$'){throw 'Invalid web version'}
$repoRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$expectedVersion=([xml](Get-Content -LiteralPath (Join-Path $repoRoot 'Directory.Build.props') -Raw)).Project.PropertyGroup.Version + '-web'
if($Version -ne $expectedVersion){throw 'Package version differs from source product version'}
$commit=(& git -C $repoRoot rev-parse HEAD).Trim()
if($LASTEXITCODE -ne 0){throw 'Unable to resolve source commit'}
$dirty=@(& git -C $repoRoot status --porcelain)
if($LASTEXITCODE -ne 0 -or $dirty.Count){throw 'Packaging requires a clean source checkout'}
$packageRoot=Join-Path $repoRoot "artifacts/packages/ScreenPrompt-$Version"
$zipPath="$packageRoot.zip"
$extractRoot="$packageRoot-extracted"
$receiptPath="$packageRoot.receipt.json"
foreach($path in @($packageRoot,$zipPath,$extractRoot,$receiptPath)){
  if(Test-Path -LiteralPath $path){throw "Package destination already exists: $path"}
}
$allowed=@(
  'web/index.html','web/styles.css','web/app.mjs',
  'web/lib/annotations.mjs','web/lib/capture.mjs','web/lib/domain.mjs','web/lib/export.mjs',
  'web/lib/media.mjs','web/lib/review.mjs','web/lib/storage.mjs','web/lib/zip.mjs',
  'web/fonts/Barlow-Regular.woff2','web/fonts/Barlow-SemiBold.woff2','web/fonts/Barlow-Bold.woff2','web/fonts/BigShouldersText-SemiBold.woff2','web/fonts/BigShouldersText-Bold.woff2','web/fonts/OFL-Barlow.txt','web/fonts/OFL-BigShoulders.txt',
  'scripts/Start-Web.ps1','scripts/Stop-Web.ps1','scripts/Serve-Web.mjs','docs/WEBBVERSION.md'
)
$webFiles=@(Get-ChildItem -LiteralPath (Join-Path $repoRoot 'web') -File -Recurse | Where-Object { $_.FullName -notmatch '[\\/]tests[\\/]' })
if($webFiles.Count -ne @($allowed | Where-Object { $_ -like 'web/*' }).Count){throw 'Unexpected web product file count'}
foreach($file in $webFiles){
  if($file.FullName.Substring($repoRoot.Length+1).Replace('\','/') -cnotin $allowed){throw 'Unexpected web product file'}
}
$files=@(foreach($relative in $allowed){
  $source=Join-Path $repoRoot $relative
  $file=Get-Item -LiteralPath $source
  if($file.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Product symlink forbidden'}
  [ordered]@{path=$relative;bytes=$file.Length;sha256=Get-ScreenPromptSha256 $source}
})
if($Preflight){@{preflightPassed=$true;version=$Version;sourceCommit=$commit;fileCount=$files.Count;noArchiveWritten=$true}|ConvertTo-Json;return}
# The ZIP gets its release name last, after verification, so an interrupted run never leaves a finished-looking package.
$stagedZip="$zipPath.partial-"+[Guid]::NewGuid().ToString('N')
$completed=$false
try{
  [void][IO.Directory]::CreateDirectory($packageRoot)
  foreach($entry in $files){
    $target=Join-Path $packageRoot $entry.path
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
    Copy-Item -LiteralPath (Join-Path $repoRoot $entry.path) -Destination $target
    if((Get-ScreenPromptSha256 $target) -ne $entry.sha256){throw 'Source changed during packaging'}
  }
  $manifest=@{version=$Version;sourceCommit=$commit;sourceDirty=$false;createdUtc=[DateTime]::UtcNow.ToString('o');files=$files}
  $manifestPath=Join-Path $packageRoot 'manifest.json'
  $manifest|ConvertTo-Json -Depth 5|Set-Content -LiteralPath $manifestPath -Encoding UTF8
  $archiveFiles=@($files)+@(@{path='manifest.json';bytes=(Get-Item -LiteralPath $manifestPath).Length;sha256=Get-ScreenPromptSha256 $manifestPath})
  Add-Type -AssemblyName System.IO.Compression.FileSystem
  Add-Type -AssemblyName System.IO.Compression
  $createdZip=[IO.Compression.ZipFile]::Open($stagedZip,[IO.Compression.ZipArchiveMode]::Create)
  try{
    foreach($entry in $archiveFiles){
      [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($createdZip,(Join-Path $packageRoot $entry.path),$entry.path,[IO.Compression.CompressionLevel]::Optimal)
    }
  }finally{$createdZip.Dispose()}
  $zip=[IO.Compression.ZipFile]::OpenRead($stagedZip)
  try{
    if($zip.Entries.Count -ne $archiveFiles.Count){throw 'Unexpected archive entry count'}
    foreach($entry in $zip.Entries){
      $expected=@($archiveFiles|Where-Object path -CEQ $entry.FullName)
      if($expected.Count -ne 1 -or $entry.Length -ne $expected[0].bytes -or $entry.FullName.Contains('\')){throw 'Unexpected archive entry'}
      $stream=$entry.Open();$hash=[Security.Cryptography.SHA256]::Create()
      try{$actual=[BitConverter]::ToString($hash.ComputeHash($stream)).Replace('-','')}finally{$stream.Dispose();$hash.Dispose()}
      if($actual -ne $expected[0].sha256){throw 'Archive bytes differ from source'}
    }
  }finally{$zip.Dispose()}
  [IO.Compression.ZipFile]::ExtractToDirectory($stagedZip,$extractRoot)
  foreach($entry in $archiveFiles){
    if((Get-ScreenPromptSha256 (Join-Path $extractRoot $entry.path)) -ne $entry.sha256){throw "Extracted file mismatch: $($entry.path)"}
  }
  $receipt=@{version=$Version;sourceCommit=$commit;sourceDirty=$false;zip=$zipPath;zipBytes=(Get-Item -LiteralPath $stagedZip).Length;zipSha256=Get-ScreenPromptSha256 $stagedZip;manifestSha256=Get-ScreenPromptSha256 $manifestPath;fileCount=$files.Count;extractedRoot=$extractRoot;allExtractedFilesMatch=$true;archiveEntriesVerified=$true}
  $receipt|ConvertTo-Json -Depth 5|Set-Content -LiteralPath $receiptPath -Encoding UTF8
  [IO.File]::Move($stagedZip,$zipPath)
  $completed=$true
}finally{
  if(-not $completed){Remove-UnfinishedPackage @($stagedZip,$packageRoot,$extractRoot,$receiptPath)}
}
$receipt|ConvertTo-Json -Compress
