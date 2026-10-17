$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Support.ps1')
$projectRoot = Split-Path -Parent $PSScriptRoot
$releaseRoot = Join-Path $projectRoot 'artifacts\release\win-x64'
$destinationRoot = Join-Path $projectRoot 'artifacts\packages'
New-Item -ItemType Directory -Path $destinationRoot -Force | Out-Null
$archive = Join-Path $destinationRoot 'ScreenPrompt-0.1.0-win-x64.zip'
Add-Type -AssemblyName System.IO.Compression.FileSystem
if (Test-Path -LiteralPath $archive) { Remove-Item -LiteralPath $archive }
[IO.Compression.ZipFile]::CreateFromDirectory($releaseRoot, $archive)
$files = foreach ($file in Get-ChildItem -LiteralPath $releaseRoot -File) {
    [pscustomobject]@{ name=$file.Name; bytes=$file.Length; sha256=(Get-ScreenPromptSha256 $file.FullName) }
}
$zip = [IO.Compression.ZipFile]::OpenRead($archive)
try {
    if ($zip.Entries.Count -ne @($files).Count) { throw 'Archive file count differs from release.' }
    foreach ($entry in $zip.Entries) {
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
    version='0.1.0'; packagedAtUtc=[DateTime]::UtcNow.ToString('O'); sourceCommit=$sourceCommit
    platform='Windows x64'; requiredRuntime='.NET 10 Windows Desktop Runtime'; selfContained=$false
    archive=$archive; archiveSha256=(Get-ScreenPromptSha256 $archive); archiveEntriesVerified=$true; files=@($files)
}
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $destinationRoot 'manifest.json') -Encoding UTF8
[pscustomobject]$manifest | Select-Object version,sourceCommit,archive,archiveSha256 | ConvertTo-Json
