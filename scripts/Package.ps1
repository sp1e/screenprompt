param([string]$ApplicationDirectory = 'artifacts\candidate-1.0\win-x64', [string]$Version = '1.0.0', [switch]$Preflight)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Support.ps1')
$projectRoot = Split-Path -Parent $PSScriptRoot
$releaseRoot = [IO.Path]::GetFullPath($(if ([IO.Path]::IsPathRooted($ApplicationDirectory)) { $ApplicationDirectory } else { Join-Path $projectRoot $ApplicationDirectory })).TrimEnd([char[]]'\/')
$destinationRoot = Join-Path $projectRoot 'artifacts\packages'
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid version.' }
$sourceCommit = (& git -C $projectRoot rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Unable to resolve source commit.' }
$dirty = @(& git -C $projectRoot status --porcelain)
if ($LASTEXITCODE -ne 0 -or $dirty.Count) { throw 'Packaging requires a clean source checkout.' }
$expectedVersion = ([xml](Get-Content -LiteralPath (Join-Path $projectRoot 'Directory.Build.props') -Raw)).Project.PropertyGroup.Version
if ($Version -ne $expectedVersion) { throw 'Package version differs from source product version.' }
$archive = Join-Path $destinationRoot ('ScreenPrompt-' + $Version + '-win-x64.zip')
$manifestPath = Join-Path $destinationRoot ('manifest-' + $Version + '.json')
foreach ($path in @($archive, $manifestPath)) {
    if (Test-Path -LiteralPath $path) { throw "Package destination already exists: $path" }
}
$build = Get-Content -LiteralPath "$releaseRoot.build.json" -Raw | ConvertFrom-Json
if ($build.sourceDirty -or $build.sourceCommit -ne $sourceCommit -or $build.version -ne $Version) { throw 'Candidate must be built from this clean source commit.' }
$allowed = @(
    'ScreenPrompt.CaptureContract.dll','ScreenPrompt.CaptureContract.pdb','ScreenPrompt.deps.json','ScreenPrompt.dll','ScreenPrompt.exe',
    'ScreenPrompt.Media.dll','ScreenPrompt.Media.pdb','ScreenPrompt.pdb','ScreenPrompt.runtimeconfig.json','ScreenPrompt.Transcription.dll','ScreenPrompt.Transcription.pdb',
    'Fonts/OFL-Barlow.txt','Fonts/OFL-BigShoulders.txt','capture/LICENSE.ScreenRecorderLib.txt','capture/ScreenPrompt.CaptureContract.dll','capture/ScreenPrompt.CaptureContract.pdb',
    'capture/ScreenPrompt.CaptureWorker.deps.json','capture/ScreenPrompt.CaptureWorker.dll','capture/ScreenPrompt.CaptureWorker.exe',
    'capture/ScreenPrompt.CaptureWorker.pdb','capture/ScreenPrompt.CaptureWorker.runtimeconfig.json',
    'capture/ScreenRecorderLib.dll','capture/ScreenRecorderLib.pdb','capture/ScreenRecorderLib.xml'
)
$pins = Get-Content -LiteralPath "$releaseRoot.pins.json" -Raw | ConvertFrom-Json
if ($build.runtimeIncluded) { $allowed += @($pins.runtimeFiles | ForEach-Object { 'transcription/' + $_.Name }); $allowed += 'transcription/LICENSE-whisper.cpp.txt' }
$files = @(foreach ($file in Get-ChildItem -LiteralPath $releaseRoot -File -Recurse) {
    if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Product symlink forbidden.' }
    if ($file.Name -like 'ScreenPrompt*.dll' -and $file.VersionInfo.ProductVersion.Split('+')[0] -ne $Version) { throw "Candidate version mismatch: $($file.FullName)" }
    [pscustomobject]@{name=$file.FullName.Substring($releaseRoot.Length+1).Replace('\','/');bytes=$file.Length;sha256=(Get-ScreenPromptSha256 $file.FullName)}
})
if ($files.Count -ne $allowed.Count -or @($files | Where-Object { $_.name -cnotin $allowed }).Count) { throw 'Candidate file allowlist mismatch.' }
if (@($build.files).Count -ne $files.Count) { throw 'Candidate file count changed since build.' }
foreach ($file in $files) {
    $record = @($build.files | Where-Object name -CEQ $file.name)
    if ($record.Count -ne 1 -or $record[0].sha256 -ne $file.sha256 -or $record[0].bytes -ne $file.bytes) { throw 'Candidate bytes changed since build.' }
}
if ($Preflight) { @{preflightPassed=$true;version=$Version;sourceCommit=$sourceCommit;fileCount=$files.Count;noArchiveWritten=$true} | ConvertTo-Json; return }
New-Item -ItemType Directory -Path $destinationRoot -Force | Out-Null
Add-Type -AssemblyName System.IO.Compression.FileSystem
Add-Type -AssemblyName System.IO.Compression
# The archive gets its release name last, after verification, so an interrupted run never leaves a finished-looking package.
$stagedArchive = "$archive.partial-" + [Guid]::NewGuid().ToString('N')
$completed = $false
try {
    $createdZip = [IO.Compression.ZipFile]::Open($stagedArchive, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($file in $files) {
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($createdZip, (Join-Path $releaseRoot $file.name), $file.name, [IO.Compression.CompressionLevel]::Optimal)
        }
    } finally { $createdZip.Dispose() }
    $zip = [IO.Compression.ZipFile]::OpenRead($stagedArchive)
    try {
        if ($zip.Entries.Count -ne $files.Count) { throw 'Archive file count differs from release.' }
        foreach ($entry in $zip.Entries) {
            $expected = @($files | Where-Object name -CEQ $entry.FullName)
            if ($expected.Count -ne 1 -or $expected[0].bytes -ne $entry.Length -or $entry.FullName.Contains('\')) { throw 'Unexpected archive entry.' }
            $stream = $entry.Open()
            $algorithm = [Security.Cryptography.SHA256]::Create()
            try { $hash = [BitConverter]::ToString($algorithm.ComputeHash($stream)).Replace('-','') }
            finally { $stream.Dispose(); $algorithm.Dispose() }
            if ($hash -ne $expected[0].sha256) { throw 'Archive bytes differ from verified release.' }
        }
    } finally { $zip.Dispose() }
    $manifest = [ordered]@{
        version=$Version; packagedAtUtc=[DateTime]::UtcNow.ToString('O'); sourceCommit=$sourceCommit; sourceDirty=$false
        productVersion=(Get-Item -LiteralPath (Join-Path $releaseRoot 'ScreenPrompt.dll')).VersionInfo.ProductVersion
        platform='Windows x64'; requiredRuntime='.NET 10 Windows Desktop Runtime'; selfContained=$false
        archive=$archive; archiveSha256=(Get-ScreenPromptSha256 $stagedArchive); archiveEntriesVerified=$true; files=$files
    }
    $manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $manifestPath -Encoding UTF8
    [IO.File]::Move($stagedArchive, $archive)
    $completed = $true
} finally {
    if (-not $completed) { Remove-UnfinishedPackage @($stagedArchive, $manifestPath) }
}
[pscustomobject]$manifest | Select-Object version,sourceCommit,archive,archiveSha256 | ConvertTo-Json
