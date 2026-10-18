param(
    [string]$ApplicationDirectory = 'artifacts\candidate-1.0\win-x64',
    [string]$ReportDirectory = 'artifacts\verification\v1.0\native',
    [string]$VideoSource = 'artifacts\verification\samples\video-probe.mp4',
    [string]$SpeechSource = 'artifacts\verification\phase3-research\generic-english.wav',
    [string]$RuntimeDirectory, [string]$ModelPath = 'artifacts\dependencies\models\ggml-base-q5_1.bin',
    [string]$DependencyPinsPath, [string]$Only, [switch]$Summarize, [switch]$Preflight
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Support.ps1')
$projectRoot = Split-Path -Parent $PSScriptRoot
function Resolve-Input([string]$path) { [IO.Path]::GetFullPath($(if ([IO.Path]::IsPathRooted($path)) { $path } else { Join-Path $projectRoot $path })) }
$candidate = Resolve-Input $ApplicationDirectory
$reports = Resolve-Input $ReportDirectory
$source = Resolve-Input $VideoSource
$speech = Resolve-Input $SpeechSource
$runtime = if ($RuntimeDirectory) { Resolve-Input $RuntimeDirectory } else { Join-Path $candidate 'transcription' }
$model = Resolve-Input $ModelPath
$pinsPath = if ($DependencyPinsPath) { Resolve-Input $DependencyPinsPath } else { "$candidate.pins.json" }
$pins = Get-Content -LiteralPath $pinsPath -Raw | ConvertFrom-Json
$version = ([xml](Get-Content -LiteralPath (Join-Path $projectRoot 'Directory.Build.props') -Raw)).Project.PropertyGroup.Version
foreach ($file in @(Get-ChildItem -LiteralPath $candidate -Filter 'ScreenPrompt*.dll' -File -Recurse)) {
    if ($file.VersionInfo.ProductVersion.Split('+')[0] -ne $version) { throw "Candidate version mismatch: $($file.FullName)" }
}
foreach ($inputPath in @($source, $speech, $model, (Join-Path $candidate 'ScreenPrompt.dll'), (Join-Path $candidate 'capture\ScreenPrompt.CaptureWorker.dll'))) {
    if (-not (Test-Path -LiteralPath $inputPath -PathType Leaf)) { throw "Required local input missing: $inputPath" }
}
if ((Get-Item -LiteralPath $model).Length -ne $pins.modelBytes -or (Get-ScreenPromptSha256 $model) -ne $pins.modelSha256) { throw 'Model pin mismatch.' }
foreach ($file in $pins.runtimeFiles) {
    $path = Join-Path $runtime $file.Name
    if ((Get-Item -LiteralPath $path).Length -ne $file.Bytes -or (Get-ScreenPromptSha256 $path) -ne $file.Sha256) { throw 'Runtime pin mismatch.' }
}
$archive = Join-Path $projectRoot ('artifacts\dependencies\whisper-bin-x64-v' + $pins.version + '.zip')
if ((Get-ScreenPromptSha256 $archive) -ne $pins.archiveSha256) { throw 'Local installer fixture pin mismatch.' }
if ($Preflight) {
    [ordered]@{preflightPassed=$true; candidate=$candidate; version=$version; appSha256=(Get-ScreenPromptSha256 (Join-Path $candidate 'ScreenPrompt.dll')); modelSha256=(Get-ScreenPromptSha256 $model); reportDirectory=$reports; noTestsRun=$true} | ConvertTo-Json
    return
}
if (-not $Summarize -and (Test-Path -LiteralPath $reports)) { throw 'Report destination already exists; choose a new report directory.' }
New-Item -ItemType Directory -Path $reports -Force | Out-Null
$suiteRuns = @()
Push-Location -LiteralPath $projectRoot
try {
    foreach ($suite in @('ScreenPrompt.Verification','ScreenPrompt.Media.Verification','ScreenPrompt.Capture.Verification','ScreenPrompt.Ui.Verification','ScreenPrompt.Transcription.Verification','ScreenPrompt.Prompt.Ui.Verification')) {
        if ($Summarize) { continue }
        if ($Only -and $suite -ne $Only) { continue }
        $arguments = @('build',('tests/' + $suite + '/' + $suite + '.csproj'),'-c','Release','-r','win-x64','--nologo')
        $platformFolder = 'bin\Release'
        if ($suite -eq 'ScreenPrompt.Capture.Verification') { $arguments += '-p:Platform=x64'; $platformFolder = 'bin\x64\Release' }
        & dotnet @arguments
        if ($LASTEXITCODE -ne 0) { throw "Verifier build failed: $suite" }
        $binaryRoot = Join-Path (Join-Path (Join-Path $projectRoot ('tests\' + $suite)) $platformFolder) 'net10.0-windows\win-x64'
        $subjects = if ($suite -eq 'ScreenPrompt.Capture.Verification') { @('capture\ScreenPrompt.CaptureWorker.dll','capture\ScreenPrompt.CaptureContract.dll') }
            else { @('ScreenPrompt.dll','ScreenPrompt.Media.dll','ScreenPrompt.Transcription.dll','ScreenPrompt.CaptureContract.dll') }
        foreach ($subject in $subjects) {
            $from = Join-Path $candidate $subject
            $to = Join-Path $binaryRoot (Split-Path -Leaf $subject)
            Copy-Item -LiteralPath $from -Destination $to -Force
            if ((Get-ScreenPromptSha256 $from) -ne (Get-ScreenPromptSha256 $to)) { throw 'Subject copy identity mismatch.' }
        }
        $executable = Join-Path $binaryRoot ($suite + '.exe')
        if ($suite -eq 'ScreenPrompt.Verification') {
            & $executable --clipboard-readiness
            $clipboardReady = $LASTEXITCODE -eq 0
            # The core verifier checks again and skips guarded clipboard cases if preservation fails.
        }
        switch ($suite) {
            'ScreenPrompt.Verification' { & $executable --output (Join-Path $reports 'core.json') --video-source $source --phase3 --speech-source $speech --runtime $runtime --model $model }
            'ScreenPrompt.Media.Verification' { & $executable --output (Join-Path $reports 'media.json') }
            'ScreenPrompt.Capture.Verification' { & $executable (Join-Path $reports 'capture.json') }
            'ScreenPrompt.Ui.Verification' { & $executable --report (Join-Path $reports 'ui-close.json') --source $source }
            'ScreenPrompt.Transcription.Verification' { & $executable --root $projectRoot --runtime $runtime --model $model --speech $speech --output (Join-Path $reports 'engine') }
            'ScreenPrompt.Prompt.Ui.Verification' { & $executable --report (Join-Path $reports 'prompt-ui.json') --data-root (Join-Path $reports 'prompt-ui') }
        }
        $suiteRuns += [ordered]@{suite=$suite; exitCode=$LASTEXITCODE}
        $suiteRuns | ConvertTo-Json -Depth 4 | Set-Content -Encoding UTF8 (Join-Path $reports 'run-status.json')
    }
    if (@($suiteRuns | Where-Object exitCode -ne 0).Count) { throw "One or more suites failed; inspect $reports\run-status.json and individual reports." }
    if ($Only) { return }
    $core = Get-Content -Encoding UTF8 (Join-Path $reports 'core.json') -Raw | ConvertFrom-Json
    $media = Get-Content -Encoding UTF8 (Join-Path $reports 'media.json') -Raw | ConvertFrom-Json
    $capture = Get-Content -Encoding UTF8 (Join-Path $reports 'capture.json') -Raw | ConvertFrom-Json
    $ui = Get-Content -Encoding UTF8 (Join-Path $reports 'ui-close.json') -Raw | ConvertFrom-Json
    $engine = Get-Content -Encoding UTF8 (Join-Path $reports 'engine\results.json') -Raw | ConvertFrom-Json
    $prompt = Get-Content -Encoding UTF8 (Join-Path $reports 'prompt-ui.json') -Raw | ConvertFrom-Json
    $appHash = Get-ScreenPromptSha256 (Join-Path $candidate 'ScreenPrompt.dll')
    $mediaHash = Get-ScreenPromptSha256 (Join-Path $candidate 'ScreenPrompt.Media.dll')
    $transcriptionHash = Get-ScreenPromptSha256 (Join-Path $candidate 'ScreenPrompt.Transcription.dll')
    $workerHash = Get-ScreenPromptSha256 (Join-Path $candidate 'capture\ScreenPrompt.CaptureWorker.dll')
    if ($core.ProductAssemblySha256 -ne $appHash -or $ui.ProductAssemblySha256 -ne $appHash -or $prompt.ProductAssemblySha256 -ne $appHash -or $media.mediaAssemblySha256 -ne $mediaHash -or $capture.WorkerAssemblySha256 -ne $workerHash -or $engine.transcriptionAssemblySha256 -ne $transcriptionHash -or $engine.mediaAssemblySha256 -ne $mediaHash) { throw 'Tested subjects differ from candidate.' }
    $allPassed = -not (@($core.Checks | Where-Object Status -ne 'passed').Count -or @($media.checks | Where-Object Status -ne 'passed').Count -or $capture.Failed -or $ui.Failed -or $prompt.Failed -or $engine.passed -lt 51)
    $result = [pscustomobject]@{ generatedAtUtc=[DateTime]::UtcNow.ToString('O'); core=$core.Checks.Count; media=$media.checks.Count; capture=$capture.Passed; ui=$ui.Passed; engine=$engine.passed; promptUi=$prompt.Passed; allPassed=$allPassed; clipboardReadiness=$clipboardReady; skipped=@($core.Checks | Where-Object Status -eq 'skipped'); candidate=$candidate; version=$version; videoSha256=(Get-ScreenPromptSha256 $source); speechSha256=(Get-ScreenPromptSha256 $speech); modelSha256=(Get-ScreenPromptSha256 $model); appSha256=$appHash; mediaSha256=$mediaHash; transcriptionSha256=$transcriptionHash; captureWorkerSha256=$workerHash }
    $result | ConvertTo-Json -Depth 6 | Set-Content -Encoding UTF8 (Join-Path $reports 'suite.json')
    $result | ConvertTo-Json -Depth 6
    if (-not $allPassed) { throw 'Failed or skipped cases exist; suite.json records the incomplete result.' }
} finally { Pop-Location }
