param(
    [string]$ApplicationDirectory = 'artifacts\candidate-1.0\win-x64',
    [string]$ReportDirectory = 'artifacts\verification\v1.0\native',
    [string]$VideoSource = 'artifacts\verification\samples\video-probe.mp4',
    [string]$SpeechSource = 'artifacts\verification\phase3-research\generic-english.wav',
    [string]$RuntimeDirectory, [string]$ModelPath = 'artifacts\dependencies\models\ggml-base-q5_1.bin',
    [string]$DependencyPinsPath,
    [ValidateSet('ScreenPrompt.Verification','ScreenPrompt.Media.Verification','ScreenPrompt.Capture.Verification','ScreenPrompt.Ui.Verification','ScreenPrompt.Transcription.Verification','ScreenPrompt.Prompt.Ui.Verification')][string]$Only,
    [switch]$Summarize, [switch]$Preflight
)
$ErrorActionPreference = 'Stop'
if ($Only -and $Summarize) { throw 'Only and Summarize cannot be combined; a summary requires all suites.' }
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
$suiteReports = [ordered]@{
    'ScreenPrompt.Verification'='core.json'; 'ScreenPrompt.Media.Verification'='media.json'; 'ScreenPrompt.Capture.Verification'='capture.json'
    'ScreenPrompt.Ui.Verification'='ui-close.json'; 'ScreenPrompt.Transcription.Verification'='engine\results.json'; 'ScreenPrompt.Prompt.Ui.Verification'='prompt-ui.json'
}
$appHash = Get-ScreenPromptSha256 (Join-Path $candidate 'ScreenPrompt.dll')
$mediaHash = Get-ScreenPromptSha256 (Join-Path $candidate 'ScreenPrompt.Media.dll')
$transcriptionHash = Get-ScreenPromptSha256 (Join-Path $candidate 'ScreenPrompt.Transcription.dll')
$workerHash = Get-ScreenPromptSha256 (Join-Path $candidate 'capture\ScreenPrompt.CaptureWorker.dll')
function Read-SuiteReport([string]$suite) {
    $report = Get-Content -Encoding UTF8 (Join-Path $reports $suiteReports[$suite]) -Raw | ConvertFrom-Json
    $sameSubject = switch ($suite) {
        'ScreenPrompt.Media.Verification' { $report.mediaAssemblySha256 -eq $mediaHash }
        'ScreenPrompt.Capture.Verification' { $report.WorkerAssemblySha256 -eq $workerHash }
        'ScreenPrompt.Transcription.Verification' { $report.transcriptionAssemblySha256 -eq $transcriptionHash -and $report.mediaAssemblySha256 -eq $mediaHash }
        default { $report.ProductAssemblySha256 -eq $appHash }
    }
    if (-not $sameSubject) { throw "Tested subjects differ from candidate: $suite" }
    return $report
}
function Test-SuiteReport([string]$suite, $report) {
    switch ($suite) {
        { $_ -in 'ScreenPrompt.Verification','ScreenPrompt.Media.Verification' } { return -not @($report.checks | Where-Object Status -ne 'passed').Count }
        'ScreenPrompt.Transcription.Verification' { return $report.passed -ge 51 }
        default { return -not $report.Failed }
    }
}
$suiteRuns = @()
Push-Location -LiteralPath $projectRoot
try {
    foreach ($suite in $suiteReports.Keys) {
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
        $run = [ordered]@{suite=$suite; exitCode=$LASTEXITCODE}
        if ($suite -eq 'ScreenPrompt.Verification') { $run.clipboardReadiness = $clipboardReady }
        $suiteRuns += $run
        $suiteRuns | ConvertTo-Json -Depth 4 | Set-Content -Encoding UTF8 (Join-Path $reports 'run-status.json')
    }
    if ($Summarize) {
        # Reports alone cannot show that a suite exited with an error after writing its report.
        $recordedRuns = Get-Content -Encoding UTF8 (Join-Path $reports 'run-status.json') -Raw | ConvertFrom-Json
        $suiteRuns = @($recordedRuns)
        $clipboardReady = ($suiteRuns | Where-Object suite -eq 'ScreenPrompt.Verification').clipboardReadiness
    }
    $requiredSuites = if ($Only) { $Only } else { $suiteReports.Keys }
    if ((@($suiteRuns | ForEach-Object { $_.suite }) -join '|') -ne ($requiredSuites -join '|')) { throw "Required suites were not run exactly once; inspect $reports\run-status.json." }
    if (@($suiteRuns | Where-Object exitCode -ne 0).Count) { throw "One or more suites failed; inspect $reports\run-status.json and individual reports." }
    if ($Only) {
        if (-not (Test-SuiteReport $Only (Read-SuiteReport $Only))) { throw "Failed or skipped cases exist: $Only" }
        return
    }
    $core = Read-SuiteReport 'ScreenPrompt.Verification'
    $media = Read-SuiteReport 'ScreenPrompt.Media.Verification'
    $capture = Read-SuiteReport 'ScreenPrompt.Capture.Verification'
    $ui = Read-SuiteReport 'ScreenPrompt.Ui.Verification'
    $engine = Read-SuiteReport 'ScreenPrompt.Transcription.Verification'
    $prompt = Read-SuiteReport 'ScreenPrompt.Prompt.Ui.Verification'
    $allPassed = -not @($suiteReports.Keys | Where-Object { -not (Test-SuiteReport $_ (Read-SuiteReport $_)) }).Count
    $result = [pscustomobject]@{ generatedAtUtc=[DateTime]::UtcNow.ToString('O'); core=$core.Checks.Count; media=$media.checks.Count; capture=$capture.Passed; ui=$ui.Passed; engine=$engine.passed; promptUi=$prompt.Passed; allPassed=$allPassed; clipboardReadiness=$clipboardReady; skipped=@($core.Checks | Where-Object Status -eq 'skipped'); candidate=$candidate; version=$version; videoSha256=(Get-ScreenPromptSha256 $source); speechSha256=(Get-ScreenPromptSha256 $speech); modelSha256=(Get-ScreenPromptSha256 $model); appSha256=$appHash; mediaSha256=$mediaHash; transcriptionSha256=$transcriptionHash; captureWorkerSha256=$workerHash }
    $result | ConvertTo-Json -Depth 6 | Set-Content -Encoding UTF8 (Join-Path $reports 'suite.json')
    $result | ConvertTo-Json -Depth 6
    if (-not $allPassed) { throw 'Failed or skipped cases exist; suite.json records the incomplete result.' }
} finally { Pop-Location }
