param([switch]$NoOpen, [ValidateRange(1,65535)][int]$Port = 42730)
$ErrorActionPreference = 'Stop'
$webRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\web'))
$serverPath = Join-Path $PSScriptRoot 'Serve-Web.mjs'
$url = "http://127.0.0.1:$Port"
function Get-OwnServer {
    try {
        $health = Invoke-RestMethod -Uri "$url/__screenprompt_health" -TimeoutSec 2
        return ($health.application -eq 'ScreenPrompt-Web' -and $health.version -eq 1 -and $health.webRoot -eq $webRoot)
    } catch { return $false }
}
if (-not (Get-OwnServer)) {
    $node = (Get-Command node -ErrorAction Stop).Source
    $process = Start-Process -FilePath $node -ArgumentList @(('"' + $serverPath + '"'), '--port', "$Port", '--web-root', ('"' + $webRoot + '"')) -WindowStyle Hidden -PassThru
    $ready = $false
    for ($attempt = 0; $attempt -lt 25; $attempt++) {
        Start-Sleep -Milliseconds 200
        if (Get-OwnServer) { $ready = $true; break }
        if ($process.HasExited) { break }
    }
    if (-not $ready) { throw "ScreenPrompt kunde inte starta på port $Port. En annan server kan använda porten." }
}
if (-not $NoOpen) { Start-Process $url }
Write-Output "ScreenPrompt: $url"
