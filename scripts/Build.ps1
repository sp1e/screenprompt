param([switch]$Verify, [string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$destination = if ($OutputDirectory) { [IO.Path]::GetFullPath((Join-Path $projectRoot $OutputDirectory)) } else { Join-Path $projectRoot 'artifacts\release\win-x64' }
Push-Location -LiteralPath $projectRoot
try {
    & dotnet publish src/ScreenPrompt.Windows/ScreenPrompt.Windows.csproj -c Release -r win-x64 --self-contained false -o $destination --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }
    & dotnet publish src/ScreenPrompt.CaptureWorker/ScreenPrompt.CaptureWorker.csproj -c Release -r win-x64 -p:Platform=x64 --self-contained false -o (Join-Path $destination 'capture') --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Capture worker build failed.' }
    if ($Verify) {
        & dotnet run --project tests/ScreenPrompt.Verification/ScreenPrompt.Verification.csproj -c Release -- --output (Join-Path $projectRoot 'artifacts\verification\core-tests.json')
        if ($LASTEXITCODE -ne 0) { throw 'Behavioral verification failed.' }
    }
    Write-Output $destination
} finally { Pop-Location }
