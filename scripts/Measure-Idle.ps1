param(
    [int]$WarmupSeconds = 15,
    [int]$SampleSeconds = 60,
    [switch]$ExerciseEditor,
    [switch]$ExerciseWorkflow,
    [string]$ApplicationDirectory = 'artifacts\release\win-x64',
    [switch]$ExerciseTranscription,
    [string]$SpeechSource = 'artifacts\verification\phase3-research\generic-english.wav',
    [string]$ReportDirectory = 'artifacts\verification'
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Support.ps1')
$projectRoot = Split-Path -Parent $PSScriptRoot
$executable = Join-Path (Join-Path $projectRoot $ApplicationDirectory) 'ScreenPrompt.exe'
$verificationRoot = Join-Path $projectRoot $ReportDirectory
New-Item -ItemType Directory -Path $verificationRoot -Force | Out-Null
if (-not (Test-Path -LiteralPath $executable)) { throw 'Run Build.ps1 first.' }
if (Get-Process -Name ScreenPrompt -ErrorAction SilentlyContinue) { throw 'ScreenPrompt is already running. Close it before measurement.' }
$mode = if ($ExerciseTranscription) { 'after-transcription-cycles' } elseif ($ExerciseWorkflow) { 'after-workflow-cycles' } elseif ($ExerciseEditor) { 'after-editor-cycles' } else { 'fresh-tray' }
$argumentText = '--tray'
$expectedCycles = if ($ExerciseEditor) { 12 } else { 3 }
if ($ExerciseTranscription) {
    $workflowReport = Join-Path $verificationRoot 'transcription-cycles.json'
    if (Test-Path -LiteralPath $workflowReport) { Remove-Item -LiteralPath $workflowReport }
    $speech = [IO.Path]::GetFullPath((Join-Path $projectRoot $SpeechSource))
    if (-not (Test-Path -LiteralPath $speech)) { throw 'Synthetic speech fixture missing.' }
    $argumentText += ' --exercise-transcription --speech-source "' + $speech + '" --exercise-report "' + $workflowReport + '"'
}
if ($ExerciseEditor) {
    $workflowReport = Join-Path $verificationRoot 'editor-cycles.json'
    if (Test-Path -LiteralPath $workflowReport) { Remove-Item -LiteralPath $workflowReport }
    $argumentText += ' --exercise-editor --exercise-report "' + $workflowReport + '"'
}
if ($ExerciseWorkflow) {
    $workflowReport = Join-Path $verificationRoot 'workflow-cycles.json'
    if (Test-Path -LiteralPath $workflowReport) { Remove-Item -LiteralPath $workflowReport }
    $argumentText += ' --exercise-workflow --exercise-report "' + $workflowReport + '"'
}
$ownedProcess = Start-Process -FilePath $executable -ArgumentList $argumentText -WindowStyle Hidden -PassThru
$samples = [System.Collections.Generic.List[object]]::new()
$family = [System.Collections.Generic.HashSet[int]]::new()
[void]$family.Add($ownedProcess.Id)
$logicalProcessors = [Environment]::ProcessorCount
$lastCpu = [TimeSpan]::Zero
$cpuByProcess = @{}
try {
    if ($ExerciseEditor -or $ExerciseWorkflow -or $ExerciseTranscription) {
        $workflowWait = [Diagnostics.Stopwatch]::StartNew()
        while (-not (Test-Path -LiteralPath $workflowReport)) {
            if ($ownedProcess.HasExited -or $workflowWait.Elapsed.TotalSeconds -gt 180) { throw 'Workflow did not finish normally.' }
            Start-Sleep -Milliseconds 500
        }
        $workflow = Get-Content -LiteralPath $workflowReport -Raw | ConvertFrom-Json
        if ($workflow.failed -or $workflow.cycles.Count -ne $expectedCycles) { throw 'Workflow cycle verification failed.' }
    }
    # Sampling runs outside the application and introduces no product polling loop.
    Start-Sleep -Seconds $WarmupSeconds
    $ownedProcess.Refresh()
    if ($ownedProcess.HasExited) { throw 'Measured process exited during warmup.' }
    $stopwatch = [Diagnostics.Stopwatch]::StartNew()
    $previousSeconds = 0.0
    for ($sampleIndex = 0; $sampleIndex -le $SampleSeconds; $sampleIndex++) {
        do {
            $addedChild = $false
            $descendantFilter = ($family | ForEach-Object { 'ParentProcessId = ' + $_ }) -join ' OR '
            foreach ($candidate in (Get-CimInstance Win32_Process -Filter $descendantFilter)) {
                if ($family.Add([int]$candidate.ProcessId)) { $addedChild = $true }
            }
        } while ($addedChild)
        $members = foreach ($processIdValue in $family) {
            $member = Get-Process -Id $processIdValue -ErrorAction SilentlyContinue
            if ($null -ne $member) {
                $member.Refresh()
                $cpuByProcess[$processIdValue] = $member.TotalProcessorTime.TotalSeconds
                [pscustomobject]@{ id=$member.Id; name=$member.ProcessName; workingSetBytes=$member.WorkingSet64; privateBytes=$member.PrivateMemorySize64; handles=$member.HandleCount; threads=$member.Threads.Count }
            }
        }
        if ($null -eq (Get-Process -Id $ownedProcess.Id -ErrorAction SilentlyContinue)) { throw 'Measured root process stopped.' }
        $cpuSeconds = ($cpuByProcess.Values | Measure-Object -Sum).Sum
        $elapsed = $stopwatch.Elapsed.TotalSeconds
        if ($sampleIndex -gt 0) {
            $samples.Add([pscustomobject]@{
                elapsedSeconds = [math]::Round($elapsed, 3)
                cpuPercent = [math]::Round(100 * ($cpuSeconds - $lastCpu) / ($elapsed - $previousSeconds) / $logicalProcessors, 5)
                workingSetBytes = ($members | Measure-Object workingSetBytes -Sum).Sum
                privateBytes = ($members | Measure-Object privateBytes -Sum).Sum
                processes = @($members)
            })
        }
        $lastCpu = $cpuSeconds
        $previousSeconds = $elapsed
        if ($sampleIndex -lt $SampleSeconds) {
            $nextTarget = [double]($sampleIndex + 1)
            $delayMs = [int][math]::Max(0, ($nextTarget - $stopwatch.Elapsed.TotalSeconds) * 1000)
            if ($delayMs -gt 0) { Start-Sleep -Milliseconds $delayMs }
        }
    }
    $averageCpu = ($samples | Measure-Object cpuPercent -Average).Average
    $peakWorkingSet = ($samples | Measure-Object workingSetBytes -Maximum).Maximum
    $peakPrivateBytes = ($samples | Measure-Object privateBytes -Maximum).Maximum
    $report = [ordered]@{
        generatedAtUtc = [DateTime]::UtcNow.ToString('O')
        mode=$mode; executable=$executable; sha256=(Get-ScreenPromptSha256 $executable)
        assemblySha256=(Get-ScreenPromptSha256 (Join-Path (Split-Path -Parent $executable) 'ScreenPrompt.dll'))
        warmupSeconds=$WarmupSeconds; sampleCount=$samples.Count; measuredSeconds=$stopwatch.Elapsed.TotalSeconds; logicalProcessors=$logicalProcessors
        cpuDefinition='sum of own process-tree CPU time / wall time / logical processor count * 100'
        memoryDefinition='sum of resident Working Set and Private Bytes, all observed own descendants retained in ledger'
        averageCpuPercent=$averageCpu
        peakWorkingSetMiB=[math]::Round($peakWorkingSet/1MB,2)
        peakPrivateMiB=[math]::Round($peakPrivateBytes/1MB,2)
        cpuTargetPassed=($averageCpu -lt 0.5)
        memoryTargetPassed=($peakWorkingSet -lt 100000000 -and $peakPrivateBytes -lt 100000000)
        samples=$samples
    }
    $report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $verificationRoot "idle-$mode.json") -Encoding UTF8
    [pscustomobject]$report | Select-Object mode,sampleCount,averageCpuPercent,peakWorkingSetMiB,peakPrivateMiB,cpuTargetPassed,memoryTargetPassed | ConvertTo-Json
} finally {
    # The shutdown command targets only the instance this script started. No Stop-Process on user apps.
    if (-not $ownedProcess.HasExited) {
        $shutdown = Start-Process -FilePath $executable -ArgumentList '--shutdown' -WindowStyle Hidden -PassThru
        [void]$shutdown.WaitForExit(5000)
        if (-not $ownedProcess.WaitForExit(5000)) { throw 'Owned measurement instance did not stop normally.' }
    }
    if ($ownedProcess.ExitCode -ne 0) { throw "Owned measurement instance exited with code $($ownedProcess.ExitCode)." }
    $ownedProcess.Dispose()
}
