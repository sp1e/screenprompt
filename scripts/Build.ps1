param([switch]$Verify, [string]$OutputDirectory = 'artifacts\candidate-1.0\win-x64')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Support.ps1')
$projectRoot = Split-Path -Parent $PSScriptRoot
$destination = [IO.Path]::GetFullPath($(if ([IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory } else { Join-Path $projectRoot $OutputDirectory })).TrimEnd([char[]]'\/')
$receiptPath = "$destination.build.json"
$pinsPath = "$destination.pins.json"
foreach ($path in @($destination, $receiptPath, $pinsPath)) {
    if (Test-Path -LiteralPath $path) { throw "Build destination already exists; choose a new candidate directory: $path" }
}
Push-Location -LiteralPath $projectRoot
try {
    $sourceCommit = (& git rev-parse HEAD).Trim()
    if ($LASTEXITCODE -ne 0) { throw 'Unable to resolve source commit.' }
    $sourceDirty = [bool](& git status --porcelain)
    if ($LASTEXITCODE -ne 0) { throw 'Unable to read source status.' }
    & dotnet publish src/ScreenPrompt.Windows/ScreenPrompt.Windows.csproj -c Release -r win-x64 --self-contained false -o $destination --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }
    & dotnet publish src/ScreenPrompt.CaptureWorker/ScreenPrompt.CaptureWorker.csproj -c Release -r win-x64 -p:Platform=x64 -p:RestoreLockedMode=true --self-contained false -o (Join-Path $destination 'capture') --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Capture worker build failed.' }
    $application = Join-Path $destination 'ScreenPrompt.exe'
    $pinProcess = Start-Process -FilePath $application -ArgumentList ('--dependency-pins "' + $pinsPath + '"') -WindowStyle Hidden -PassThru
    $pinProcess.WaitForExit()
    if ($pinProcess.ExitCode -ne 0) { throw 'Dependency pin discovery failed.' }
    $pins = Get-Content -LiteralPath $pinsPath -Raw | ConvertFrom-Json
    $runtimeSource = Join-Path $projectRoot ('artifacts\dependencies\whisper.cpp-v' + $pins.version + '\Release')
    $runtimeTarget = Join-Path $destination 'transcription'
    $runtimeIncluded = Test-Path -LiteralPath $runtimeSource
    if ($runtimeIncluded) {
        New-Item -ItemType Directory -Path $runtimeTarget -Force | Out-Null
        foreach ($file in $pins.runtimeFiles) {
            $source = Join-Path $runtimeSource $file.Name
            if ((Get-Item -LiteralPath $source).Length -ne $file.Bytes -or (Get-ScreenPromptSha256 $source) -ne $file.Sha256) { throw 'Native transcription runtime identity mismatch.' }
            Copy-Item -LiteralPath $source -Destination (Join-Path $runtimeTarget $file.Name)
        }
        [IO.File]::WriteAllText((Join-Path $runtimeTarget 'LICENSE-whisper.cpp.txt'), $pins.engineLicense, [Text.UTF8Encoding]::new($false))
    } else { Write-Warning 'Pinned transcription runtime not found locally. Use the app model installation button when you want to download it.' }
    $modelSource = Join-Path $projectRoot ('artifacts\dependencies\models\' + $pins.modelName)
    if (Test-Path -LiteralPath $modelSource) {
        if ((Get-Item -LiteralPath $modelSource).Length -ne $pins.modelBytes -or (Get-ScreenPromptSha256 $modelSource) -ne $pins.modelSha256) { throw 'Local model identity mismatch.' }
    } else { Write-Warning 'Optional local model fixture is absent; transcription verification requires an explicit model path.' }
    # A build never prepares the shared user model or calls --install-local.
    $version = ([xml](Get-Content -LiteralPath (Join-Path $projectRoot 'Directory.Build.props') -Raw)).Project.PropertyGroup.Version
    $files = @(Get-ChildItem -LiteralPath $destination -File -Recurse | Sort-Object FullName | ForEach-Object {
        if ($_.Name -like 'ScreenPrompt*.dll' -and $_.VersionInfo.ProductVersion.Split('+')[0] -ne $version) { throw "Product version mismatch: $($_.FullName)" }
        [ordered]@{name=$_.FullName.Substring($destination.Length+1).Replace('\','/'); bytes=$_.Length; sha256=(Get-ScreenPromptSha256 $_.FullName)}
    })
    if ((& git rev-parse HEAD).Trim() -ne $sourceCommit) { throw 'Source commit changed during build.' }
    $sourceDirty = $sourceDirty -or [bool](& git status --porcelain)
    [ordered]@{builtAtUtc=[DateTime]::UtcNow.ToString('O'); sourceCommit=$sourceCommit; sourceDirty=$sourceDirty; version=$version; applicationDirectory=$destination; runtimeIncluded=$runtimeIncluded; files=$files} |
        ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $receiptPath -Encoding UTF8
    if ($Verify) {
        & (Join-Path $PSScriptRoot 'Verify-Release.ps1') -ApplicationDirectory $destination -ReportDirectory "$destination.verification"
    }
    Write-Output $destination
} finally { Pop-Location }
