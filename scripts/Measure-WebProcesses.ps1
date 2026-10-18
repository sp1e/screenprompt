param([Parameter(Mandatory=$true)][int]$RootProcessId,[int]$WarmupSeconds=15,[int]$SampleSeconds=60,[Parameter(Mandatory=$true)][string]$OutputPath)
$ErrorActionPreference='Stop'
$rootBefore=Get-Process -Id $RootProcessId
$rootStart=$rootBefore.StartTime.ToUniversalTime().ToString('o')
$cores=[Environment]::ProcessorCount
Start-Sleep -Seconds $WarmupSeconds
$ledger=@{}; $samples=@(); $clock=[Diagnostics.Stopwatch]::StartNew()
for($index=0;;$index++) {
  $sampleStarted=$clock.Elapsed.TotalMilliseconds
  $inventory=@(Get-CimInstance Win32_Process | Select-Object ProcessId,ParentProcessId)
  $owned=[Collections.Generic.HashSet[int]]::new(); [void]$owned.Add($RootProcessId)
  do { $added=$false; foreach($entry in $inventory){if($owned.Contains([int]$entry.ParentProcessId) -and $owned.Add([int]$entry.ProcessId)){$added=$true}} } while($added)
  $ws=[long]0; $private=[long]0; $delta=0.0; $processes=@()
  foreach($processId in $owned){
    $process=Get-Process -Id $processId -ErrorAction SilentlyContinue
    if(!$process){continue}
    $identity="$processId/$($process.StartTime.ToUniversalTime().Ticks)"
    $cpu=$process.TotalProcessorTime.TotalSeconds
    if($ledger.ContainsKey($identity)){$delta += [Math]::Max(0,$cpu-$ledger[$identity].cpu)}
    $ledger[$identity]=@{cpu=$cpu;name=$process.ProcessName;pid=$processId;start=$process.StartTime.ToUniversalTime().ToString('o')}
    $ws+=$process.WorkingSet64; $private+=$process.PrivateMemorySize64
    $processes+=@{pid=$processId;name=$process.ProcessName;workingSet=$process.WorkingSet64;privateBytes=$process.PrivateMemorySize64}
  }
  $samples+=[pscustomobject]@{elapsed=$clock.Elapsed.TotalSeconds;cpuDeltaSeconds=$delta;workingSetBytes=$ws;privateBytes=$private;processes=$processes}
  if($index -gt 0 -and $clock.Elapsed.TotalSeconds-$samples[0].elapsed -ge $SampleSeconds){break}
  $pauseMilliseconds=[Math]::Max(1,1000-($clock.Elapsed.TotalMilliseconds-$sampleStarted))
  Start-Sleep -Milliseconds ([int]$pauseMilliseconds)
}
$interval=$samples[-1].elapsed-$samples[0].elapsed
$cpuSeconds=($samples | Select-Object -Skip 1 | Measure-Object -Property cpuDeltaSeconds -Sum).Sum
$rootAfter=Get-Process -Id $RootProcessId -ErrorAction Stop
if($rootAfter.StartTime.ToUniversalTime().ToString('o') -ne $rootStart){throw 'Browser PID identity changed'}
$report=@{rootPid=$RootProcessId;rootStartUtc=$rootStart;logicalProcessors=$cores;warmupSeconds=$WarmupSeconds;requestedSampleSeconds=$SampleSeconds;actualSeconds=$interval;cpuPercent=100*$cpuSeconds/$interval/$cores;peakWorkingSetBytes=($samples|Measure-Object workingSetBytes -Maximum).Maximum;peakPrivateBytes=($samples|Measure-Object privateBytes -Maximum).Maximum;processLedger=@($ledger.Values);samples=$samples;forcedGC=$false;method='Sum of own browser root and discovered descendants; WS includes shared pages per process; no user browser processes';}
$report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $OutputPath -Encoding UTF8
[pscustomobject]$report | Select-Object rootPid,actualSeconds,cpuPercent,peakWorkingSetBytes,peakPrivateBytes | ConvertTo-Json -Compress
