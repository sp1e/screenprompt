param([ValidateRange(1,65535)][int]$Port=42730)
$ErrorActionPreference='Stop'
$webRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../web'))
$serverPath=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot 'Serve-Web.mjs'))
try{$health=Invoke-RestMethod -Uri "http://127.0.0.1:$Port/__screenprompt_health" -TimeoutSec 2}catch{Write-Output 'Ingen webbserver svarar på vald port.';exit 0}
if($health.application -ne 'ScreenPrompt-Web' -or $health.version -ne 1 -or $health.webRoot -ne $webRoot){throw 'Porten tillhör inte denna ScreenPrompt-kopia.'}
$serverProcess=Get-CimInstance Win32_Process -Filter "ProcessId=$([int]$health.processId)"
if(!$serverProcess -or $serverProcess.Name -ne 'node.exe' -or $serverProcess.CommandLine.IndexOf($serverPath,[StringComparison]::OrdinalIgnoreCase) -lt 0 -or $serverProcess.CommandLine.IndexOf($webRoot,[StringComparison]::OrdinalIgnoreCase) -lt 0){throw 'Processens identitet kunde inte bekräftas; ingen process avslutades.'}
Stop-Process -Id ([int]$health.processId) -ErrorAction Stop
Write-Output 'ScreenPrompts lokala webbserver är avslutad.'
