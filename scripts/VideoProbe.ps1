$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Support.ps1')
$projectRoot = Split-Path -Parent $PSScriptRoot
$verificationRoot = Join-Path $projectRoot 'artifacts\verification'
$sampleRoot = Join-Path $verificationRoot 'samples'
New-Item -ItemType Directory -Path $sampleRoot -Force | Out-Null
$videoPath = Join-Path $sampleRoot 'video-probe.mp4'
$hardwareLog = Join-Path $verificationRoot 'hardware-encoder.txt'
$softwareLog = Join-Path $verificationRoot 'software-encoder.txt'
$encoder = 'h264_amf'
# Windows PowerShell 5.1 turns redirected native stderr into a terminating error under Stop, so a missing AMF runtime must not end the probe.
$hardwareExit = & { $ErrorActionPreference = 'Continue'; & ffmpeg -hide_banner -loglevel error -f lavfi -i 'testsrc2=size=1280x720:rate=30' -t 2 -an -c:v h264_amf -quality speed -y $videoPath 2> $hardwareLog; $LASTEXITCODE }
if ($hardwareExit -ne 0) {
    $encoder = 'libx264'
    & ffmpeg -hide_banner -loglevel error -f lavfi -i 'testsrc2=size=1280x720:rate=30' -t 2 -an -c:v libx264 -preset ultrafast -y $videoPath 2> $softwareLog
    if ($LASTEXITCODE -ne 0) { throw 'Both synthetic video encoders failed.' }
}
$probeLines = & ffprobe -v error -count_frames -show_entries 'stream=codec_name,width,height,nb_read_frames' -show_entries 'format=duration' -of json $videoPath
if ($LASTEXITCODE -ne 0) { throw 'ffprobe failed.' }
$probe = ($probeLines -join "`n") | ConvertFrom-Json
if ($probe.streams[0].codec_name -ne 'h264' -or [int]$probe.streams[0].nb_read_frames -ne 60) { throw 'Unexpected encoded frame count or codec.' }
& ffmpeg -hide_banner -loglevel error -i $videoPath -f null - 2> (Join-Path $verificationRoot 'video-decode.txt')
if ($LASTEXITCODE -ne 0) { throw 'Complete video decode failed.' }
$report = [ordered]@{
    generatedAtUtc = [DateTime]::UtcNow.ToString('O')
    scope = 'Synthetic 2-second encode/decode proof; NOT screen recording or audio capture acceptance'
    encoder = $encoder
    hardwareEncoderSucceeded = ($hardwareExit -eq 0)
    path = $videoPath
    sha256 = Get-ScreenPromptSha256 $videoPath
    bytes = (Get-Item -LiteralPath $videoPath).Length
    decodedFrames = [int]$probe.streams[0].nb_read_frames
    probe = $probe
}
$report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $verificationRoot 'video-probe.json') -Encoding UTF8
[pscustomobject]$report | Select-Object scope,encoder,hardwareEncoderSucceeded,bytes,decodedFrames | ConvertTo-Json
