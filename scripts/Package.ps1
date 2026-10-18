param([string]$ApplicationDirectory = 'artifacts\release\win-x64', [string]$Version = '0.3.0')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Support.ps1')
$projectRoot = Split-Path -Parent $PSScriptRoot
$releaseRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot $ApplicationDirectory)).TrimEnd([char[]]'\/')
$destinationRoot = Join-Path $projectRoot 'artifacts\packages'
New-Item -ItemType Directory -Path $destinationRoot -Force | Out-Null
$archive = Join-Path $destinationRoot ('ScreenPrompt-' + $Version + '-win-x64.zip')
Add-Type -AssemblyName System.IO.Compression.FileSystem
Add-Type -AssemblyName System.IO.Compression
if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive }
$files = foreach ($file in Get-ChildItem -LiteralPath $releaseRoot -File -Recurse) {
    $relativeName = $file.FullName.Substring($releaseRoot.Length + 1).Replace('\','/')
    [pscustomobject]@{ name=$relativeName; bytes=$file.Length; sha256=(Get-ScreenPromptSha256 $file.FullName) }
}
# Windows PowerShell's legacy ZipFile can emit backslash entries. Name each
# entry explicitly so nested capture files use standard ZIP path separators.
$createdZip = [IO.Compression.ZipFile]::Open($archive, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($file in $files) {
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($createdZip, (Join-Path $releaseRoot $file.name), $file.name, [IO.Compression.CompressionLevel]::Optimal)
    }
} finally { $createdZip.Dispose() }
$zip = [IO.Compression.ZipFile]::OpenRead($archive)
try {
    $entries = @($zip.Entries | Where-Object { -not $_.FullName.EndsWith('/') })
    if ($entries.Count -ne @($files).Count) { throw 'Archive file count differs from release.' }
    foreach ($entry in $entries) {
        $expected = @($files | Where-Object name -eq $entry.FullName)
        if ($expected.Count -ne 1 -or $expected[0].bytes -ne $entry.Length) { throw 'Unexpected archive entry.' }
        $stream = $entry.Open()
        $algorithm = [Security.Cryptography.SHA256]::Create()
        try { $hash = [BitConverter]::ToString($algorithm.ComputeHash($stream)).Replace('-','') }
        finally { $stream.Dispose(); $algorithm.Dispose() }
        if ($hash -ne $expected[0].sha256) { throw 'Archive bytes differ from verified release.' }
    }
} finally { $zip.Dispose() }
$sourceCommit = & git -C $projectRoot rev-parse HEAD
if ($LASTEXITCODE -ne 0) { throw 'Unable to resolve source commit.' }
$manifest = [ordered]@{
    version=$Version; packagedAtUtc=[DateTime]::UtcNow.ToString('O'); sourceCommit=$sourceCommit
    sourceDirty=([bool](& git -C $projectRoot status --porcelain))
    productVersion=(Get-Item -LiteralPath (Join-Path $releaseRoot 'ScreenPrompt.dll')).VersionInfo.ProductVersion
    platform='Windows x64'; requiredRuntime='.NET 10 Windows Desktop Runtime'; selfContained=$false
    archive=$archive; archiveSha256=(Get-ScreenPromptSha256 $archive); archiveEntriesVerified=$true; files=@($files)
}
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $destinationRoot ('manifest-' + $Version + '.json')) -Encoding UTF8
[pscustomobject]$manifest | Select-Object version,sourceCommit,archive,archiveSha256 | ConvertTo-Json
