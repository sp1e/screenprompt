param([string]$ApplicationDirectory = 'artifacts\candidate-0.3\win-x64')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Support.ps1')
$root = Split-Path -Parent $PSScriptRoot
$application = Join-Path (Join-Path $root $ApplicationDirectory) 'ScreenPrompt.exe'
$reports = Join-Path $root 'artifacts\verification\phase3'
$speech = Join-Path $root 'artifacts\verification\phase3-research\generic-english.wav'
$cycleReport = Join-Path $reports 'active-cycles.json'
New-Item -ItemType Directory -Path $reports -Force | Out-Null
if (Get-Process -Name ScreenPrompt -ErrorAction SilentlyContinue) { throw 'Close ScreenPrompt before measurement.' }
if (Test-Path -LiteralPath $cycleReport) { Remove-Item -LiteralPath $cycleReport }
$owned = Start-Process -FilePath $application -ArgumentList ('--transcription-proof "' + $speech + '" "' + $cycleReport + '"') -WindowStyle Hidden -PassThru
$family = @{ $owned.Id = $owned }
$cpu = @{}
$samples = [Collections.Generic.List[object]]::new()
$timer = [Diagnostics.Stopwatch]::StartNew()
try {
    while (-not $owned.HasExited) {
        if ($timer.Elapsed.TotalSeconds -gt 120) { throw 'Active proof timed out.' }
        do {
            $added = $false
            $filter = ($family.Keys | ForEach-Object { 'ParentProcessId = ' + $_ }) -join ' OR '
            foreach ($candidate in (Get-CimInstance Win32_Process -Filter $filter)) {
                $idValue = [int]$candidate.ProcessId
                if (-not $family.ContainsKey($idValue)) {
                    $process = Get-Process -Id $idValue -ErrorAction SilentlyContinue
                    if ($process) { $family[$idValue] = $process; $added = $true }
                }
            }
        } while ($added)
        $members = foreach ($idValue in @($family.Keys)) {
            $member = $family[$idValue]
            try {
                $member.Refresh()
                $cpu[$idValue] = $member.TotalProcessorTime.TotalSeconds
                if (-not $member.HasExited) { [pscustomobject]@{ id=$idValue; name=$member.ProcessName; workingSetBytes=$member.WorkingSet64; privateBytes=$member.PrivateMemorySize64 } }
            } catch [InvalidOperationException] { }
        }
        $samples.Add([pscustomobject]@{ elapsedSeconds=$timer.Elapsed.TotalSeconds; workingSetBytes=($members | Measure-Object workingSetBytes -Sum).Sum; privateBytes=($members | Measure-Object privateBytes -Sum).Sum; processes=@($members) })
        Start-Sleep -Milliseconds 100
    }
    $owned.WaitForExit()
    if ($owned.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $cycleReport)) { throw 'Active transcription diagnostic failed.' }
    $cycles = Get-Content -LiteralPath $cycleReport -Raw | ConvertFrom-Json
    if ($cycles.cycles.Count -ne 3 -or -not $cycles.cycles[1].cancelled) { throw 'Active cycle outcomes differ.' }
    foreach ($idValue in $family.Keys) {
        $member = $family[$idValue]
        try { $cpu[$idValue] = $member.TotalProcessorTime.TotalSeconds } catch [InvalidOperationException] { }
        if (-not $member.HasExited) { throw 'Observed child survived completed diagnostic.' }
    }
    $elapsed = $timer.Elapsed.TotalSeconds
    $cpuSeconds = ($cpu.Values | Measure-Object -Sum).Sum
    $report = [ordered]@{ generatedAtUtc=[DateTime]::UtcNow.ToString('O'); assemblySha256=(Get-ScreenPromptSha256 (Join-Path (Split-Path -Parent $application) 'ScreenPrompt.dll'));
        method='Two completed local synthetic speech jobs and one cancellation, file preparation, hidden prompt reviews and session cleanup; no recording devices or clipboard; 100ms polling plus CIM discovery can miss very short-lived children';
        elapsedSeconds=$elapsed; observedCpuSeconds=$cpuSeconds; observedAverageCpuPercent=(100*$cpuSeconds/$elapsed/[Environment]::ProcessorCount);
        peakWorkingSetMiB=[math]::Round(($samples | Measure-Object workingSetBytes -Maximum).Maximum/1MB,2);
        peakPrivateMiB=[math]::Round(($samples | Measure-Object privateBytes -Maximum).Maximum/1MB,2);
        allObservedProcessesReleased=$true; observedProcessCount=$family.Count; cycles=$cycles; samples=$samples }
    $report | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $reports 'active-transcription.json') -Encoding UTF8
    [pscustomobject]$report | Select-Object elapsedSeconds,observedAverageCpuPercent,peakWorkingSetMiB,peakPrivateMiB,observedProcessCount,allObservedProcessesReleased | ConvertTo-Json
} finally {
    if (-not $owned.HasExited) { $owned.Kill(); $owned.WaitForExit() }
    foreach ($process in $family.Values) { $process.Dispose() }
}
