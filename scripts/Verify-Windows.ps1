param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'Support.ps1')
if (-not $SkipBuild) { & (Join-Path $PSScriptRoot 'Build.ps1') }
& (Join-Path $PSScriptRoot 'VideoProbe.ps1')
$verification = Join-Path $projectRoot 'artifacts\verification'
Push-Location -LiteralPath $projectRoot
try {
    & dotnet run --project tests/ScreenPrompt.Verification/ScreenPrompt.Verification.csproj -c Release -r win-x64 -- --output (Join-Path $verification 'core-tests.json') --video-source (Join-Path $verification 'samples\video-probe.mp4')
    if ($LASTEXITCODE -ne 0) { throw 'Core verification failed.' }
    $app = Join-Path $projectRoot 'artifacts\release\win-x64\ScreenPrompt.exe'
    $productAssembly = Join-Path (Split-Path -Parent $app) 'ScreenPrompt.dll'
    $testReport = Get-Content -LiteralPath (Join-Path $verification 'core-tests.json') -Raw | ConvertFrom-Json
    if ($testReport.ProductAssemblySha256 -ne (Get-ScreenPromptSha256 $productAssembly)) { throw 'Tested assembly differs from published product.' }
    if (@($testReport.Checks | Where-Object Status -ne 'passed').Count -gt 0) { throw 'Core checks contain skipped or failed cases; review clipboard availability.' }
    $previousDataRoot = $env:SCREENPROMPT_DATA_ROOT
    try {
        $env:SCREENPROMPT_DATA_ROOT = Join-Path $verification 'ui-proof-data'
        $ui = Start-Process -FilePath $app -ArgumentList ('--ui-proof "' + (Join-Path $verification 'ui') + '"') -WindowStyle Hidden -PassThru
        $ui.WaitForExit()
        if ($ui.ExitCode -ne 0) { throw 'UI render proof failed.' }
    } finally { $env:SCREENPROMPT_DATA_ROOT = $previousDataRoot }
    & (Join-Path $PSScriptRoot 'Measure-Idle.ps1')
    & (Join-Path $PSScriptRoot 'Measure-Idle.ps1') -ExerciseEditor
    $cycles = Get-Content -LiteralPath (Join-Path $verification 'editor-cycles.json') -Raw | ConvertFrom-Json
    if ($cycles.cycles.Count -ne 12) { throw 'Expected twelve editor cycles.' }
    $tail = @($cycles.cycles | Select-Object -Skip 2)
    $gdi = $tail | Measure-Object gdiHandles -Minimum -Maximum
    $user = $tail | Measure-Object userHandles -Minimum -Maximum
    if ($gdi.Maximum - $gdi.Minimum -gt 1 -or $user.Maximum - $user.Minimum -gt 2) { throw 'GUI resource count did not stabilize after warmup.' }
    foreach ($name in @('idle-fresh-tray.json','idle-after-editor-cycles.json')) {
        $measurement = Get-Content -LiteralPath (Join-Path $verification $name) -Raw | ConvertFrom-Json
        if (-not $measurement.cpuTargetPassed -or -not $measurement.memoryTargetPassed) { throw "Resource target missed: $name" }
    }
} finally { Pop-Location }
