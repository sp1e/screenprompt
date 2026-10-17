param(
    [Parameter(Mandatory=$true)][string]$SyntheticSource,
    [string]$ApplicationDirectory = 'artifacts\candidate\win-x64'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Support.ps1')
$projectRoot = Split-Path -Parent $PSScriptRoot
$source = [IO.Path]::GetFullPath((Join-Path $projectRoot $SyntheticSource))
$verificationRoot = [IO.Path]::GetFullPath((Join-Path $projectRoot 'artifacts\verification'))
if (-not $source.StartsWith($verificationRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Use a synthetic verification source only.' }
$applicationRoot = Join-Path $projectRoot $ApplicationDirectory
& dotnet build (Join-Path $projectRoot 'tests\ScreenPrompt.Media.Verification') -c Release -r win-x64 --nologo
if ($LASTEXITCODE -ne 0) { throw 'Export measurement host failed to build.' }
$hostRoot = Join-Path $projectRoot 'tests\ScreenPrompt.Media.Verification\bin\Release\net10.0-windows\win-x64'
$candidateMedia = Join-Path $applicationRoot 'ScreenPrompt.Media.dll'
$measuredMedia = Join-Path $hostRoot 'ScreenPrompt.Media.dll'
Copy-Item -LiteralPath $candidateMedia -Destination $measuredMedia -Force
if ((Get-ScreenPromptSha256 $candidateMedia) -ne (Get-ScreenPromptSha256 $measuredMedia)) { throw 'Measurement subject differs from candidate.' }
$reportPath = Join-Path $verificationRoot 'export-performance.json'
& (Join-Path $hostRoot 'ScreenPrompt.Media.Verification.exe') --export-proof $source $reportPath
if ($LASTEXITCODE -ne 0) { throw 'Export measurement failed.' }
$report = Get-Content -LiteralPath $reportPath -Raw | ConvertFrom-Json
if ($report.mediaAssemblySha256 -ne (Get-ScreenPromptSha256 $candidateMedia)) { throw 'Export measured the wrong media assembly.' }
& ffmpeg -nostdin -v error -threads 2 -i $report.output -f null -
if ($LASTEXITCODE -ne 0) { throw 'Full edited video decode failed.' }
Add-Type -AssemblyName System.Drawing
$frames = foreach ($instant in @(10, [Math]::Floor($report.result.DurationSeconds - 2))) {
    $framePath = Join-Path (Split-Path -Parent $report.output) ('quality-' + $instant + '.png')
    & ffmpeg -nostdin -v error -threads 2 -ss $instant -i $report.output -frames:v 1 -y $framePath
    if ($LASTEXITCODE -ne 0) { throw 'Edited frame decode failed.' }
    $bitmap = [Drawing.Bitmap]::new($framePath)
    try {
        $black = 0; $points = 0
        for ($y=15; $y -lt $bitmap.Height-15; $y+=17) { for ($x=15; $x -lt $bitmap.Width-15; $x+=17) {
            $color = $bitmap.GetPixel($x,$y); $points++
            if ($color.R + $color.G + $color.B -lt 20) { $black++ }
        } }
        [pscustomobject]@{ instant=$instant; blackFraction=$black/[double]$points; sha256=(Get-ScreenPromptSha256 $framePath) }
    } finally { $bitmap.Dispose() }
}
$pixelPassed = @($frames | Where-Object blackFraction -gt .03).Count -eq 0 -and $frames[0].sha256 -ne $frames[1].sha256
$report | Add-Member NoteProperty completeDecodePassed $true
$report | Add-Member NoteProperty pixelQualityPassed $pixelPassed
$report | Add-Member NoteProperty frames @($frames)
$report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $reportPath -Encoding UTF8
if (-not $pixelPassed) { throw 'Edited output failed changing-frame pixel quality.' }
$report | Select-Object elapsedSeconds,encoder,averageCpuPercent,peakWorkingSetMiB,peakPrivateMiB,outputBytes,completeDecodePassed,pixelQualityPassed | ConvertTo-Json
