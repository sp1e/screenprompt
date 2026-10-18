param([switch]$Verify, [string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Support.ps1')
$projectRoot = Split-Path -Parent $PSScriptRoot
$destination = if ($OutputDirectory) { [IO.Path]::GetFullPath((Join-Path $projectRoot $OutputDirectory)) } else { Join-Path $projectRoot 'artifacts\release\win-x64' }
Push-Location -LiteralPath $projectRoot
try {
    & dotnet publish src/ScreenPrompt.Windows/ScreenPrompt.Windows.csproj -c Release -r win-x64 --self-contained false -o $destination --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }
    & dotnet publish src/ScreenPrompt.CaptureWorker/ScreenPrompt.CaptureWorker.csproj -c Release -r win-x64 -p:Platform=x64 --self-contained false -o (Join-Path $destination 'capture') --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Capture worker build failed.' }
    $verification = Join-Path $projectRoot 'artifacts\verification'
    New-Item -ItemType Directory -Path $verification -Force | Out-Null
    $application = Join-Path $destination 'ScreenPrompt.exe'
    $pinsPath = Join-Path $verification 'phase3-dependency-pins.json'
    $pinProcess = Start-Process -FilePath $application -ArgumentList ('--dependency-pins "' + $pinsPath + '"') -WindowStyle Hidden -PassThru
    $pinProcess.WaitForExit()
    if ($pinProcess.ExitCode -ne 0) { throw 'Dependency pin discovery failed.' }
    $pins = Get-Content -LiteralPath $pinsPath -Raw | ConvertFrom-Json
    $runtimeSource = Join-Path $projectRoot ('artifacts\dependencies\whisper.cpp-v' + $pins.version + '\Release')
    $runtimeTarget = Join-Path $destination 'transcription'
    if (Test-Path -LiteralPath $runtimeSource) {
        New-Item -ItemType Directory -Path $runtimeTarget -Force | Out-Null
        foreach ($file in $pins.runtimeFiles) {
            $source = Join-Path $runtimeSource $file.Name
            if ((Get-Item -LiteralPath $source).Length -ne $file.Bytes -or (Get-ScreenPromptSha256 $source) -ne $file.Sha256) { throw 'Native transcription runtime identity mismatch.' }
            Copy-Item -LiteralPath $source -Destination (Join-Path $runtimeTarget $file.Name) -Force
        }
    }
    $modelSource = Join-Path $projectRoot ('artifacts\dependencies\models\' + $pins.modelName)
    if (Test-Path -LiteralPath $modelSource) {
        if ((Get-Item -LiteralPath $modelSource).Length -ne $pins.modelBytes -or (Get-ScreenPromptSha256 $modelSource) -ne $pins.modelSha256) { throw 'Local model identity mismatch.' }
        New-Item -ItemType Directory -Path $pins.modelDirectory -Force | Out-Null
        $modelTarget = Join-Path $pins.modelDirectory $pins.modelName
        if (-not (Test-Path -LiteralPath $modelTarget) -or (Get-ScreenPromptSha256 $modelTarget) -ne $pins.modelSha256) { Copy-Item -LiteralPath $modelSource -Destination $modelTarget -Force }
    }
    $installReport = Join-Path $verification 'phase3-dependency-install.json'
    $installer = Start-Process -FilePath $application -ArgumentList ('--install-local "' + $installReport + '"') -WindowStyle Hidden -PassThru
    $installer.WaitForExit()
    if ($installer.ExitCode -ne 0 -or -not (Get-Content -LiteralPath $installReport -Raw | ConvertFrom-Json).installed) { throw 'Local transcription dependency preparation failed.' }
    if ($Verify) {
        & dotnet run --project tests/ScreenPrompt.Verification/ScreenPrompt.Verification.csproj -c Release -- --output (Join-Path $projectRoot 'artifacts\verification\core-tests.json')
        if ($LASTEXITCODE -ne 0) { throw 'Behavioral verification failed.' }
    }
    Write-Output $destination
} finally { Pop-Location }
