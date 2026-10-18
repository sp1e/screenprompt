param([string]$ApplicationDirectory = 'artifacts\candidate-0.3\win-x64', [string]$Only, [switch]$Summarize)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Support.ps1')
$projectRoot = Split-Path -Parent $PSScriptRoot
$candidate = Join-Path $projectRoot $ApplicationDirectory
$reports = Join-Path $projectRoot 'artifacts\verification\phase3'
New-Item -ItemType Directory -Path $reports -Force | Out-Null
$source = Join-Path $projectRoot 'artifacts\verification\samples\video-probe.mp4'
$speech = Join-Path $projectRoot 'artifacts\verification\phase3-research\generic-english.wav'
$runtime = Join-Path $candidate 'transcription'
$pins = Get-Content -LiteralPath (Join-Path $projectRoot 'artifacts\verification\phase3-dependency-pins.json') -Raw | ConvertFrom-Json
$model = Join-Path $pins.modelDirectory $pins.modelName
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
        switch ($suite) {
            'ScreenPrompt.Verification' { & $executable --output (Join-Path $reports 'core.json') --video-source $source --phase3 --speech-source $speech --runtime $runtime --model $model }
            'ScreenPrompt.Media.Verification' { & $executable --output (Join-Path $reports 'media.json') }
            'ScreenPrompt.Capture.Verification' { & $executable (Join-Path $reports 'capture.json') }
            'ScreenPrompt.Ui.Verification' { & $executable --report (Join-Path $reports 'ui-close.json') --source $source }
            'ScreenPrompt.Transcription.Verification' { & $executable --root $projectRoot --runtime $runtime --model $model --speech $speech --output (Join-Path $reports 'engine') }
            'ScreenPrompt.Prompt.Ui.Verification' { & $executable --report (Join-Path $reports 'prompt-ui.json') --data-root (Join-Path $reports 'prompt-ui') }
        }
        if ($LASTEXITCODE -ne 0) { throw "Verification failed: $suite" }
    }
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
    if (@($core.Checks | Where-Object Status -ne 'passed').Count -or @($media.checks | Where-Object Status -ne 'passed').Count -or $capture.Failed -or $ui.Failed -or $prompt.Failed -or $engine.passed -lt 51) { throw 'Failed or skipped cases exist.' }
    $result = [pscustomobject]@{ generatedAtUtc=[DateTime]::UtcNow.ToString('O'); core=$core.Checks.Count; media=$media.checks.Count; capture=$capture.Passed; ui=$ui.Passed; engine=$engine.passed; promptUi=$prompt.Passed; allPassed=$true; appSha256=$appHash; mediaSha256=$mediaHash; transcriptionSha256=$transcriptionHash; captureWorkerSha256=$workerHash }
    $result | ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $reports 'suite.json')
    $result | ConvertTo-Json
} finally { Pop-Location }
