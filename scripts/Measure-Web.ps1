param([ValidateRange(3,3)][int]$Cycles=3,[ValidateRange(15,15)][int]$WarmupSeconds=15,[ValidateRange(60,60)][int]$SampleSeconds=60)
$ErrorActionPreference='Stop'
$repoRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Write-Output 'Mäter isolerat browserträd: tom baseline, vila före/efter tre cykler, 720p-inspelning till automatisk femminutersgräns och aktiv export. Inga riktiga enheter används.'
& node (Join-Path $repoRoot 'web/tests/browser-proof.mjs') --suite measure
if($LASTEXITCODE -ne 0){throw 'Webbens resursprov misslyckades.'}
