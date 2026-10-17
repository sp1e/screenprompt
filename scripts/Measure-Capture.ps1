param([int]$Seconds = 300, [ValidateSet('hardware','software','aligned','software-lowlatency')][string]$Mode = 'software-lowlatency', [string]$ApplicationDirectory = 'artifacts\candidate\win-x64')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Support.ps1')
$projectRoot = Split-Path -Parent $PSScriptRoot
$worker = Join-Path (Join-Path $projectRoot $ApplicationDirectory) 'capture\ScreenPrompt.CaptureWorker.exe'
$proofRoot = Join-Path $projectRoot ('artifacts\verification\capture-' + $Mode + '-' + [Guid]::NewGuid().ToString('N'))
$info = [Diagnostics.ProcessStartInfo]::new($worker)
$info.UseShellExecute = $false; $info.CreateNoWindow = $true; $info.WindowStyle = 'Hidden'
$info.RedirectStandardOutput = $true; $info.RedirectStandardError = $true
# Windows PowerShell uses .NET Framework: Arguments needs explicit quoting for paths.
$info.Arguments = '--synthetic-proof "' + $proofRoot + '" ' + $Seconds
if ($Mode -ne 'hardware') { $info.Arguments += ' ' + $Mode }
$owned = [Diagnostics.Process]::Start($info)
$stdout = $owned.StandardOutput.ReadToEndAsync(); $stderr = $owned.StandardError.ReadToEndAsync()
$timer = [Diagnostics.Stopwatch]::StartNew(); $samples = [Collections.Generic.List[object]]::new()
try {
    while (-not $owned.WaitForExit(1000)) {
        $owned.Refresh()
        $samples.Add([pscustomobject]@{ seconds=$timer.Elapsed.TotalSeconds; workingSetBytes=$owned.WorkingSet64; privateBytes=$owned.PrivateMemorySize64; cpuSeconds=$owned.TotalProcessorTime.TotalSeconds; handles=$owned.HandleCount })
        if ($timer.Elapsed.TotalSeconds -gt $Seconds + 60) { throw 'Capture proof exceeded deadline.' }
    }
    $cpuSeconds = $owned.TotalProcessorTime.TotalSeconds
    $captureWallSeconds = $timer.Elapsed.TotalSeconds
    $text = $stdout.GetAwaiter().GetResult(); $errorText = $stderr.GetAwaiter().GetResult()
    $text | Set-Content -Encoding UTF8 ($proofRoot + '-events.txt')
    if ($owned.ExitCode -ne 0) { throw ('Own-window capture failed: ' + $errorText + $text) }
    $video = Join-Path $proofRoot 'recording.mp4'
    & ffmpeg -nostdin -v error -threads 2 -i $video -f null -
    if ($LASTEXITCODE -ne 0) { throw 'Full video decode failed.' }
    $probe = (& ffprobe -v error -show_entries format=duration:stream=codec_name,width,height,nb_frames -of json $video) | ConvertFrom-Json
    if ($LASTEXITCODE -ne 0) { throw 'Video probe failed.' }
    Add-Type -AssemblyName System.Drawing
    $pixelReports = foreach ($instant in @(1.1, [Math]::Max(1.5, $Seconds - 1.3))) {
        $imagePath = Join-Path $proofRoot ('decoded-' + $instant.ToString([Globalization.CultureInfo]::InvariantCulture) + '.png')
        & ffmpeg -nostdin -v error -threads 2 -ss $instant.ToString([Globalization.CultureInfo]::InvariantCulture) -i $video -frames:v 1 -y $imagePath
        if ($LASTEXITCODE -ne 0) { throw 'Frame decode failed.' }
        $bitmap = [Drawing.Bitmap]::new($imagePath)
        try {
            $black = 0; $points = 0; $red = 0; $blue = 0
            for ($y = 15; $y -lt $bitmap.Height - 15; $y += 17) {
                for ($x = 15; $x -lt $bitmap.Width - 15; $x += 17) {
                    $pixel = $bitmap.GetPixel($x,$y); $points++
                    if ($pixel.R + $pixel.G + $pixel.B -lt 20) { $black++ }
                    $red += $pixel.R; $blue += $pixel.B
                }
            }
            [pscustomobject]@{ instant=$instant; blackFraction=($black/[double]$points); meanRed=($red/[double]$points); meanBlue=($blue/[double]$points); sha256=(Get-ScreenPromptSha256 $imagePath) }
        } finally { $bitmap.Dispose() }
    }
    $pixelPassed = @($pixelReports | Where-Object blackFraction -gt .03).Count -eq 0 -and $pixelReports[0].sha256 -ne $pixelReports[1].sha256
    $report = [ordered]@{
        atUtc=[DateTime]::UtcNow.ToString('O'); scope='Own synthetic HWND only, fully occluded and non-activating; audio off; no user pixels or microphone captured'
        directory=$proofRoot; requestedSeconds=$Seconds; mode=$Mode; workerSha256=(Get-ScreenPromptSha256 (Join-Path (Split-Path -Parent $worker) 'ScreenPrompt.CaptureWorker.dll'))
        elapsedWallSeconds=$captureWallSeconds; cpuPercent=(100*$cpuSeconds/$captureWallSeconds/[Environment]::ProcessorCount)
        peakWorkingSetMiB=[math]::Round(($samples | Measure-Object workingSetBytes -Maximum).Maximum/1MB,2)
        peakPrivateMiB=[math]::Round(($samples | Measure-Object privateBytes -Maximum).Maximum/1MB,2)
        firstSteadyWorkingSetMiB=[math]::Round((@($samples | Where-Object { $_.seconds -ge 30 -and $_.seconds -lt 90 }) | Measure-Object workingSetBytes -Average).Average/1MB,2)
        finalMinuteWorkingSetMiB=[math]::Round((@($samples | Where-Object { $_.seconds -ge ($Seconds - 60) }) | Measure-Object workingSetBytes -Average).Average/1MB,2)
        video=$probe; completeDecodePassed=$true; pixelQualityPassed=$pixelPassed; frames=$pixelReports; sampleCount=$samples.Count; samples=$samples
    }
    $report | ConvertTo-Json -Depth 8 | Set-Content -Encoding UTF8 (Join-Path $proofRoot 'performance.json')
    [pscustomobject]$report | Select-Object directory,requestedSeconds,mode,cpuPercent,peakWorkingSetMiB,peakPrivateMiB,pixelQualityPassed | ConvertTo-Json
    if (-not $pixelPassed) { throw 'Decoded video contains black/corrupt pixels or has no changing frames.' }
} finally {
    if (-not $owned.HasExited) { $owned.Kill(); [void]$owned.WaitForExit(5000) }
    $owned.Dispose()
}
