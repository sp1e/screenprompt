param([switch]$Remove, [switch]$StartNow)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$app = Join-Path $projectRoot 'artifacts\release\win-x64\ScreenPrompt.exe'
if (-not (Test-Path -LiteralPath $app)) { throw 'Run Build.ps1 first.' }
$argumentText = if ($Remove) { '--disable-autostart' } else { '--enable-autostart' }
$registration = Start-Process -FilePath $app -ArgumentList $argumentText -WindowStyle Hidden -PassThru
$registration.WaitForExit()
if ($registration.ExitCode -eq 3) { throw 'Autostart is blocked for unsigned copies under OneDrive. Use a signed installation or an IT exception; see README.' }
if ($registration.ExitCode -ne 0) { throw 'Startup registration failed.' }
$statusPath = Join-Path $projectRoot 'artifacts\verification\installed-status.json'
$status = Start-Process -FilePath $app -ArgumentList ('--status "' + $statusPath + '"') -WindowStyle Hidden -PassThru
$status.WaitForExit()
if ($status.ExitCode -ne 0) { throw 'Startup status check failed.' }
$value = Get-Content -LiteralPath $statusPath -Raw | ConvertFrom-Json
if ($value.autoStartEnabled -eq [bool]$Remove) { throw 'Startup value does not match requested state.' }
if ($StartNow -and -not $Remove) { Start-Process -FilePath $app -ArgumentList '--tray' -WindowStyle Hidden }
$value | ConvertTo-Json
