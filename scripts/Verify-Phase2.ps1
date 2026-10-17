param([string]$ApplicationDirectory = 'artifacts\candidate\win-x64')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Support.ps1')
$projectRoot = Split-Path -Parent $PSScriptRoot
$candidate = Join-Path $projectRoot $ApplicationDirectory
$reports = Join-Path $projectRoot 'artifacts\verification'
$source = Join-Path $reports 'samples\video-probe.mp4'
if (-not (Test-Path -LiteralPath $source)) { & (Join-Path $PSScriptRoot 'VideoProbe.ps1') }
Push-Location -LiteralPath $projectRoot
try {
    foreach ($suite in @('ScreenPrompt.Verification','ScreenPrompt.Media.Verification','ScreenPrompt.Capture.Verification','ScreenPrompt.Ui.Verification')) {
        $project = 'tests/' + $suite + '/' + $suite + '.csproj'
        $arguments = @('build',$project,'-c','Release','-r','win-x64','--nologo')
        $platformFolder = 'bin\Release'
        if ($suite -eq 'ScreenPrompt.Capture.Verification') { $arguments += '-p:Platform=x64'; $platformFolder = 'bin\x64\Release' }
        & dotnet @arguments
        if ($LASTEXITCODE -ne 0) { throw "Verifier build failed: $suite" }
        $binaryRoot = Join-Path (Join-Path (Join-Path $projectRoot ('tests\' + $suite)) $platformFolder) 'net10.0-windows\win-x64'
        # Verify the exact delivery subjects, not a parallel rebuild with different metadata.
        $subjects = if ($suite -eq 'ScreenPrompt.Capture.Verification') {
            @('capture\ScreenPrompt.CaptureWorker.dll','capture\ScreenPrompt.CaptureContract.dll')
        } else { @('ScreenPrompt.dll','ScreenPrompt.Media.dll','ScreenPrompt.CaptureContract.dll') }
        foreach ($subject in $subjects) {
            $from = Join-Path $candidate $subject
            $to = Join-Path $binaryRoot (Split-Path -Leaf $subject)
            Copy-Item -LiteralPath $from -Destination $to -Force
            if ((Get-ScreenPromptSha256 $from) -ne (Get-ScreenPromptSha256 $to)) { throw 'Subject copy identity mismatch.' }
        }
        $executable = Join-Path $binaryRoot ($suite + '.exe')
        switch ($suite) {
            'ScreenPrompt.Verification' { & $executable --output (Join-Path $reports 'phase2-core-tests.json') --video-source $source }
            'ScreenPrompt.Media.Verification' { & $executable --output (Join-Path $reports 'phase2-media-tests.json') }
            'ScreenPrompt.Capture.Verification' { & $executable (Join-Path $reports 'capture-tests.json') }
            'ScreenPrompt.Ui.Verification' { & $executable --report (Join-Path $reports 'ui-close-tests.json') --source $source }
        }
        if ($LASTEXITCODE -ne 0) { throw "Verification failed: $suite" }
    }
    $core = Get-Content -Encoding UTF8 (Join-Path $reports 'phase2-core-tests.json') -Raw | ConvertFrom-Json
    $media = Get-Content -Encoding UTF8 (Join-Path $reports 'phase2-media-tests.json') -Raw | ConvertFrom-Json
    $capture = Get-Content -Encoding UTF8 (Join-Path $reports 'capture-tests.json') -Raw | ConvertFrom-Json
    $ui = Get-Content -Encoding UTF8 (Join-Path $reports 'ui-close-tests.json') -Raw | ConvertFrom-Json
    $appHash = Get-ScreenPromptSha256 (Join-Path $candidate 'ScreenPrompt.dll')
    $mediaHash = Get-ScreenPromptSha256 (Join-Path $candidate 'ScreenPrompt.Media.dll')
    $workerHash = Get-ScreenPromptSha256 (Join-Path $candidate 'capture\ScreenPrompt.CaptureWorker.dll')
    if ($core.ProductAssemblySha256 -ne $appHash -or $ui.ProductAssemblySha256 -ne $appHash -or $media.mediaAssemblySha256 -ne $mediaHash -or $capture.WorkerAssemblySha256 -ne $workerHash) { throw 'Tested subjects differ from candidate.' }
    if (@($core.Checks | Where-Object Status -ne 'passed').Count -or @($media.checks | Where-Object Status -ne 'passed').Count -or $capture.Failed -or $ui.Failed) { throw 'Failed or skipped cases exist.' }
    $result = [pscustomobject]@{ generatedAtUtc=[DateTime]::UtcNow.ToString('O'); core=$core.Checks.Count; media=$media.checks.Count; capture=$capture.Passed; ui=$ui.Passed; allPassed=$true; appSha256=$appHash; mediaSha256=$mediaHash; captureWorkerSha256=$workerHash }
    $result | ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $reports 'phase2-suite.json')
    $result | ConvertTo-Json
} finally { Pop-Location }
