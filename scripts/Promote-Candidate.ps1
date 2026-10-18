$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Support.ps1')
$projectRoot = Split-Path -Parent $PSScriptRoot
$artifactsRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts'))
$candidateRoot = Join-Path $artifactsRoot 'candidate-0.3\win-x64'
$installedRoot = Join-Path $artifactsRoot 'release\win-x64'
$stagedRoot = Join-Path $artifactsRoot ('release\verified-0.3-' + [Guid]::NewGuid().ToString('N'))
$rollbackRoot = Join-Path $artifactsRoot ('rollback\before-0.3-' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))
foreach ($path in @($candidateRoot,$installedRoot,$stagedRoot,$rollbackRoot)) {
    if (-not [IO.Path]::GetFullPath($path).StartsWith($artifactsRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Promotion path escaped artifacts.' }
}
if (Get-Process -Name ScreenPrompt -ErrorAction SilentlyContinue) { throw 'Close ScreenPrompt before promotion.' }
$verificationRoot = Join-Path $artifactsRoot 'verification\phase3'
$suite = Get-Content -LiteralPath (Join-Path $verificationRoot 'suite.json') -Raw | ConvertFrom-Json
$manifest = Get-Content -LiteralPath (Join-Path $artifactsRoot 'packages\manifest-0.3.0.json') -Raw | ConvertFrom-Json
if (-not $suite.allPassed -or -not $manifest.archiveEntriesVerified -or $manifest.version -ne '0.3.0' -or $manifest.sourceDirty) { throw 'Unverified candidate or uncommitted source.' }
if ((Get-ScreenPromptSha256 $manifest.archive) -ne $manifest.archiveSha256) { throw 'Archive identity changed.' }
foreach ($mode in @('fresh-tray','after-transcription-cycles')) {
    $idle = Get-Content -LiteralPath (Join-Path $verificationRoot "idle-$mode.json") -Raw | ConvertFrom-Json
    if (-not $idle.cpuTargetPassed -or -not $idle.memoryTargetPassed -or $idle.sampleCount -lt 60 -or $idle.assemblySha256 -ne $suite.appSha256) { throw 'Candidate did not pass required idle checks.' }
}
$active = Get-Content -LiteralPath (Join-Path $verificationRoot 'active-transcription.json') -Raw | ConvertFrom-Json
if (-not $active.allObservedProcessesReleased -or $active.assemblySha256 -ne $suite.appSha256) { throw 'Active process cleanup was not verified for candidate.' }
$expectedSubjects = @{ 'ScreenPrompt.dll'=$suite.appSha256; 'ScreenPrompt.Media.dll'=$suite.mediaSha256; 'ScreenPrompt.Transcription.dll'=$suite.transcriptionSha256; 'capture/ScreenPrompt.CaptureWorker.dll'=$suite.captureWorkerSha256 }
foreach ($name in $expectedSubjects.Keys) {
    if ((Get-ScreenPromptSha256 (Join-Path $candidateRoot $name)) -ne $expectedSubjects[$name]) { throw 'Candidate subject differs from test suite.' }
}
function Confirm-DeliveryFiles([string]$directory) {
    if (@(Get-ChildItem -LiteralPath $directory -File -Recurse).Count -ne $manifest.files.Count) { throw 'Delivery file count differs from archive.' }
    foreach ($file in $manifest.files) {
        $path = [IO.Path]::GetFullPath((Join-Path $directory $file.name))
        if (-not $path.StartsWith($directory + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Invalid manifest file path.' }
        if ((Get-Item -LiteralPath $path).Length -ne $file.bytes -or (Get-ScreenPromptSha256 $path) -ne $file.sha256) { throw 'Delivery bytes differ from archive.' }
    }
}
Confirm-DeliveryFiles $candidateRoot
# Stage and verify the complete new directory before moving the old installation.
Copy-Item -LiteralPath $candidateRoot -Destination $stagedRoot -Recurse
Confirm-DeliveryFiles $stagedRoot
$hadInstallation = Test-Path -LiteralPath $installedRoot
if ($hadInstallation) {
    New-Item -ItemType Directory -Path (Split-Path -Parent $rollbackRoot) -Force | Out-Null
    if (Test-Path -LiteralPath $rollbackRoot) { throw 'Rollback directory already exists.' }
    Move-Item -LiteralPath $installedRoot -Destination $rollbackRoot
}
try { Move-Item -LiteralPath $stagedRoot -Destination $installedRoot }
catch {
    if ($hadInstallation -and -not (Test-Path -LiteralPath $installedRoot)) { Move-Item -LiteralPath $rollbackRoot -Destination $installedRoot }
    throw
}
Confirm-DeliveryFiles $installedRoot
$report = [ordered]@{
    promotedAtUtc=[DateTime]::UtcNow.ToString('O'); version='0.3.0'
    installedRoot=$installedRoot; rollbackRoot=$(if ($hadInstallation) { $rollbackRoot } else { $null })
    fileCount=$manifest.files.Count; allDeliveryBytesMatch=$true
    appSha256=$suite.appSha256; mediaSha256=$suite.mediaSha256; transcriptionSha256=$suite.transcriptionSha256; captureWorkerSha256=$suite.captureWorkerSha256
    archiveSha256=$manifest.archiveSha256
}
$report | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $verificationRoot 'delivery.json') -Encoding UTF8
[pscustomobject]$report | ConvertTo-Json -Depth 4
