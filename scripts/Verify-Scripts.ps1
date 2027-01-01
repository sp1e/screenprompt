# Provar skripten i en egen provkopia under artifacts med ersättare för git, dotnet, provsviterna och appen.
# Den riktiga appen, urklippet och färdiga paket används aldrig.
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
. (Join-Path $PSScriptRoot 'Support.ps1')
$sandbox = Join-Path $projectRoot ('artifacts\verification\scripts-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$scripts = Join-Path $sandbox 'scripts'
$stubRoot = Join-Path $sandbox 'stub'
$candidate = Join-Path $sandbox 'artifacts\candidate\win-x64'
$packages = Join-Path $sandbox 'artifacts\packages'
$commit = 'a' * 40
$suites = @('ScreenPrompt.Verification','ScreenPrompt.Media.Verification','ScreenPrompt.Capture.Verification','ScreenPrompt.Ui.Verification','ScreenPrompt.Transcription.Verification','ScreenPrompt.Prompt.Ui.Verification')
$failures = [Collections.Generic.List[string]]::new()
$AfterHash = $null

function Check([string]$name, [bool]$passed, [string]$detail) {
    if ($passed) { Write-Output "passed: $name"; return }
    $failures.Add($name)
    Write-Output "failed: $name $detail"
}
function Get-Failure([scriptblock]$action) {
    try { & $action | Out-Null; return '' } catch { return $_.Exception.Message }
}
function Write-Fixture([string]$path, $value) {
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
    [IO.File]::WriteAllText($path, $(if ($value -is [string]) { $value } else { $value | ConvertTo-Json -Depth 6 }), [Text.UTF8Encoding]::new($false))
}
# Skripten som provas ärver dessa ersättare från den här omgivningen.
function git { $global:LASTEXITCODE = 0; if ($args -contains 'rev-parse') { $commit } }
function dotnet { $global:LASTEXITCODE = 0 }
function Get-Process { if ($args -contains 'ScreenPrompt') { return }; Microsoft.PowerShell.Management\Get-Process @args }

function Set-SuiteStubs {
    if (Test-Path -LiteralPath $stubRoot) { Remove-Item -LiteralPath $stubRoot -Recurse -Force }
    $hash = Get-ScreenPromptSha256 (Join-Path $candidate 'ScreenPrompt.dll')
    $passed = @(@{ Name='a'; Status='passed' }, @{ Name='b'; Status='passed' })
    Write-Fixture (Join-Path $stubRoot 'ScreenPrompt.Verification.json') @{ ProductAssemblySha256=$hash; Checks=$passed }
    Write-Fixture (Join-Path $stubRoot 'ScreenPrompt.Media.Verification.json') @{ mediaAssemblySha256=$hash; checks=$passed }
    Write-Fixture (Join-Path $stubRoot 'ScreenPrompt.Capture.Verification.json') @{ WorkerAssemblySha256=$hash; Passed=2; Failed=0 }
    Write-Fixture (Join-Path $stubRoot 'ScreenPrompt.Ui.Verification.json') @{ ProductAssemblySha256=$hash; Passed=2; Failed=0 }
    Write-Fixture (Join-Path $stubRoot 'ScreenPrompt.Transcription.Verification.json') @{ transcriptionAssemblySha256=$hash; mediaAssemblySha256=$hash; passed=51 }
    Write-Fixture (Join-Path $stubRoot 'ScreenPrompt.Prompt.Ui.Verification.json') @{ ProductAssemblySha256=$hash; Passed=2; Failed=0 }
    Write-Fixture (Join-Path $stubRoot 'clipboard-ready') 'ja'
}
function Invoke-Release([string]$reportName, [hashtable]$options) {
    & (Join-Path $scripts 'Verify-Release.ps1') -ApplicationDirectory 'artifacts\candidate\win-x64' -ReportDirectory "artifacts\reports\$reportName" -VideoSource 'fixture.bin' -SpeechSource 'fixture.bin' -ModelPath 'fixture.bin' @options
}
function Get-PackageNames { @(Get-ChildItem -LiteralPath $packages -Force -ErrorAction SilentlyContinue | ForEach-Object Name | Sort-Object) -join ', ' }

$previousStubRoot = $env:SCREENPROMPT_STUB_ROOT
try {
    # Windows PowerShell läser filer utan BOM som ANSI. Jämför parserns text med filens UTF-8-text.
    foreach ($file in Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.ps1' -File) {
        $errors = $null
        $ast = [Management.Automation.Language.Parser]::ParseFile($file.FullName, [ref]$null, [ref]$errors)
        Check "text.$($file.Name)" ($errors.Count -eq 0 -and $ast.Extent.Text -ceq [IO.File]::ReadAllText($file.FullName, [Text.Encoding]::UTF8)) 'PowerShell läser inte filens svenska tecken rätt. Spara den som UTF-8 med BOM.'
    }

    Copy-Item -LiteralPath $PSScriptRoot -Destination $scripts -Recurse
    Copy-Item -LiteralPath (Join-Path $projectRoot 'Directory.Build.props') -Destination $sandbox
    $version = ([xml](Get-Content -LiteralPath (Join-Path $sandbox 'Directory.Build.props') -Raw)).Project.PropertyGroup.Version
    # Kopians hashfunktion anropar $AfterHash så att ett prov kan störa paketeringen vid en bestämd fil.
    Add-Content -LiteralPath (Join-Path $scripts 'Support.ps1') -Encoding UTF8 -Value @'
$originalHash = ${function:Get-ScreenPromptSha256}
function Get-ScreenPromptSha256([string]$LiteralPath) {
    $value = & $originalHash $LiteralPath
    if ($AfterHash) { & $AfterHash $LiteralPath }
    return $value
}
'@
    [void][IO.Directory]::CreateDirectory($stubRoot)
    $env:SCREENPROMPT_STUB_ROOT = $stubRoot
    $stubLibrary = Join-Path $sandbox 'library.dll'
    $stubProgram = Join-Path $sandbox 'program.exe'
    Add-Type -OutputAssembly $stubLibrary -TypeDefinition ('[assembly: System.Reflection.AssemblyInformationalVersion("' + $version + '+stub")] public class StubLibrary { }')
    Add-Type -OutputAssembly $stubProgram -OutputType ConsoleApplication -TypeDefinition @'
using System; using System.IO; using System.Threading;
static class StubProgram {
    static string Value(string[] args, string key) { int i = Array.IndexOf(args, key); return i < 0 ? null : args[i + 1]; }
    static int Main(string[] args) {
        string root = Environment.GetEnvironmentVariable("SCREENPROMPT_STUB_ROOT");
        string name = Path.GetFileNameWithoutExtension(AppDomain.CurrentDomain.FriendlyName);
        string stop = Path.Combine(root, "shutdown");
        if (Array.IndexOf(args, "--shutdown") >= 0) { File.WriteAllText(stop, ""); return 0; }
        if (Array.IndexOf(args, "--tray") >= 0) {
            string cycles = Path.Combine(root, "cycles.json");
            bool reported = File.Exists(cycles);
            Thread.Sleep(500);
            if (reported) File.Copy(cycles, Value(args, "--exercise-report"), true);
            for (int i = 0; i < (reported ? 300 : 50); i++) { if (File.Exists(stop)) return 0; Thread.Sleep(100); }
            return 1;
        }
        if (Array.IndexOf(args, "--clipboard-readiness") >= 0) return File.Exists(Path.Combine(root, "clipboard-ready")) ? 0 : 2;
        string target = Value(args, "--output") ?? Value(args, "--report") ?? args[0];
        if (!target.EndsWith(".json")) target = Path.Combine(target, "results.json");
        Directory.CreateDirectory(Path.GetDirectoryName(target));
        File.Copy(Path.Combine(root, name + ".json"), target, true);
        string exit = Path.Combine(root, name + ".exit");
        return File.Exists(exit) ? int.Parse(File.ReadAllText(exit)) : 0;
    }
}
'@

    $productFiles = @(
        'ScreenPrompt.CaptureContract.dll','ScreenPrompt.CaptureContract.pdb','ScreenPrompt.deps.json','ScreenPrompt.dll','ScreenPrompt.exe',
        'ScreenPrompt.Media.dll','ScreenPrompt.Media.pdb','ScreenPrompt.pdb','ScreenPrompt.runtimeconfig.json','ScreenPrompt.Transcription.dll','ScreenPrompt.Transcription.pdb',
        'Fonts/OFL-Barlow.txt','Fonts/OFL-BigShoulders.txt','capture/LICENSE.ScreenRecorderLib.txt','capture/ScreenPrompt.CaptureContract.dll','capture/ScreenPrompt.CaptureContract.pdb',
        'capture/ScreenPrompt.CaptureWorker.deps.json','capture/ScreenPrompt.CaptureWorker.dll','capture/ScreenPrompt.CaptureWorker.exe',
        'capture/ScreenPrompt.CaptureWorker.pdb','capture/ScreenPrompt.CaptureWorker.runtimeconfig.json',
        'capture/ScreenRecorderLib.dll','capture/ScreenRecorderLib.pdb','capture/ScreenRecorderLib.xml'
    )
    foreach ($name in $productFiles) {
        $path = Join-Path $candidate $name
        if ($name -like '*ScreenPrompt*.dll') { [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path)); Copy-Item -LiteralPath $stubLibrary -Destination $path }
        elseif ($name -eq 'ScreenPrompt.exe') { Copy-Item -LiteralPath $stubProgram -Destination $path }
        else { Write-Fixture $path "syntetisk $name" }
    }
    foreach ($suite in $suites) {
        $folder = if ($suite -eq 'ScreenPrompt.Capture.Verification') { 'bin\x64\Release' } else { 'bin\Release' }
        $binaryRoot = Join-Path $sandbox "tests\$suite\$folder\net10.0-windows\win-x64"
        [void][IO.Directory]::CreateDirectory($binaryRoot)
        Copy-Item -LiteralPath $stubProgram -Destination (Join-Path $binaryRoot "$suite.exe")
    }
    $fixture = Join-Path $sandbox 'fixture.bin'
    Write-Fixture $fixture 'syntetisk indata'
    [void][IO.Directory]::CreateDirectory((Join-Path $sandbox 'artifacts\dependencies'))
    Copy-Item -LiteralPath $fixture -Destination (Join-Path $sandbox 'artifacts\dependencies\whisper-bin-x64-v0.zip')
    $fixtureHash = Get-ScreenPromptSha256 $fixture
    Write-Fixture "$candidate.pins.json" @{ version='0'; modelBytes=(Get-Item -LiteralPath $fixture).Length; modelSha256=$fixtureHash; archiveSha256=$fixtureHash; runtimeFiles=@() }

    # Verify-Release: felstavat svitnamn, överhoppade fall och felkoder får aldrig ge grönt.
    Set-SuiteStubs
    $failure = Get-Failure { Invoke-Release 'full' @{} }
    Check 'release.full' ($failure -eq '') $failure
    $summary = Get-Content -LiteralPath (Join-Path $sandbox 'artifacts\reports\full\suite.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    Check 'release.full-summary' ($summary.allPassed -and $summary.clipboardReadiness) ($summary | ConvertTo-Json -Compress)
    $failure = Get-Failure { Invoke-Release 'full' @{ Summarize=$true } }
    $summary = Get-Content -LiteralPath (Join-Path $sandbox 'artifacts\reports\full\suite.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    Check 'release.summarize-keeps-clipboard-readiness' ($failure -eq '' -and $summary.allPassed -and $summary.clipboardReadiness -eq $true) "$failure $($summary.clipboardReadiness)"
    Check 'release.only-unknown-suite' ((Get-Failure { Invoke-Release 'unknown' @{ Only='Transcription' } }) -ne '') 'Ett okänt svitnamn gav grönt.'
    foreach ($suite in $suites) {
        $failure = Get-Failure { Invoke-Release "only-$suite" @{ Only=$suite } }
        Check "release.only-$suite" ($failure -eq '') $failure
    }
    Check 'release.only-with-summarize' ((Get-Failure { Invoke-Release 'full' @{ Only='ScreenPrompt.Verification'; Summarize=$true } }) -ne '') 'Inget prov kördes, men skriptet gav grönt.'
    $core = Get-Content -LiteralPath (Join-Path $stubRoot 'ScreenPrompt.Verification.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $core.Checks[1].Status = 'skipped'
    Write-Fixture (Join-Path $stubRoot 'ScreenPrompt.Verification.json') $core
    Check 'release.only-skipped-case' ((Get-Failure { Invoke-Release 'skipped' @{ Only='ScreenPrompt.Verification' } }) -ne '') 'Ett överhoppat fall gav grönt.'
    $failure = Get-Failure { Invoke-Release 'full-skipped' @{} }
    $summary = Get-Content -LiteralPath (Join-Path $sandbox 'artifacts\reports\full-skipped\suite.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    Check 'release.full-skipped-case' ($failure -ne '' -and -not $summary.allPassed -and @($summary.skipped).Count -eq 1) "$failure $($summary.allPassed)"
    $core.Checks[1].Status = 'passed'
    $core.ProductAssemblySha256 = '0' * 64
    Write-Fixture (Join-Path $stubRoot 'ScreenPrompt.Verification.json') $core
    Check 'release.only-other-subject' ((Get-Failure { Invoke-Release 'subject' @{ Only='ScreenPrompt.Verification' } }) -ne '') 'Provet av en annan produktfil gav grönt.'
    Set-SuiteStubs
    Write-Fixture (Join-Path $stubRoot 'ScreenPrompt.Ui.Verification.exit') '3'
    Check 'release.exit-code' ((Get-Failure { Invoke-Release 'crash' @{} }) -ne '') 'En svit med felkod gav grönt.'
    Check 'release.summarize-exit-code' ((Get-Failure { Invoke-Release 'crash' @{ Summarize=$true } }) -ne '') 'Sammanfattningen godkände en svit med felkod.'
    Check 'release.summarize-writes-no-approval' (-not (Test-Path -LiteralPath (Join-Path $sandbox 'artifacts\reports\crash\suite.json'))) 'suite.json skrevs.'
    $status = Join-Path $sandbox 'artifacts\reports\full\run-status.json'
    $runs = Get-Content -LiteralPath $status -Raw -Encoding UTF8 | ConvertFrom-Json
    Write-Fixture $status @($runs | Select-Object -First 5)
    Check 'release.summarize-missing-suite' ((Get-Failure { Invoke-Release 'full' @{ Summarize=$true } }) -ne '') 'Sammanfattningen godkände fem sviter.'

    # Measure-Idle: en gammal redigerarrapport får aldrig ersätta dagens.
    $application = Join-Path $sandbox 'artifacts\app'
    [void][IO.Directory]::CreateDirectory($application)
    Copy-Item -LiteralPath $stubProgram -Destination (Join-Path $application 'ScreenPrompt.exe')
    Copy-Item -LiteralPath $stubLibrary -Destination (Join-Path $application 'ScreenPrompt.dll')
    $cycleReport = Join-Path $sandbox 'artifacts\idle\editor-cycles.json'
    $cycle = @{ gdiHandles=1; userHandles=1 }
    $measure = { & (Join-Path $scripts 'Measure-Idle.ps1') -WarmupSeconds 0 -SampleSeconds 1 -ExerciseEditor -ApplicationDirectory 'artifacts\app' -ReportDirectory 'artifacts\idle' }
    foreach ($case in @(@{ name='idle.editor-without-report'; cycles=0; passes=$false }, @{ name='idle.editor-eleven-cycles'; cycles=11; passes=$false }, @{ name='idle.editor-twelve-cycles'; cycles=12; passes=$true })) {
        Write-Fixture $cycleReport @{ method='gammal'; cycles=@(1..12 | ForEach-Object { $cycle }) }
        foreach ($name in @('shutdown','cycles.json')) { Remove-Item -LiteralPath (Join-Path $stubRoot $name) -ErrorAction SilentlyContinue }
        if ($case.cycles) { Write-Fixture (Join-Path $stubRoot 'cycles.json') @{ method='ny'; cycles=@(1..$case.cycles | ForEach-Object { $cycle }) } }
        $failure = Get-Failure $measure
        $stale = (Test-Path -LiteralPath $cycleReport) -and (Get-Content -LiteralPath $cycleReport -Raw).Contains('gammal')
        Check $case.name ((($failure -eq '') -eq $case.passes) -and -not $stale) "Fel: '$failure'. Gammal rapport kvar: $stale."
    }

    # Package och Package-Web: ett avbrott får inte lämna något som ser ut som ett färdigt paket.
    $records = @($productFiles | ForEach-Object { $path = Join-Path $candidate $_; @{ name=$_; bytes=(Get-Item -LiteralPath $path).Length; sha256=(Get-ScreenPromptSha256 $path) } })
    Write-Fixture "$candidate.build.json" @{ sourceDirty=$false; sourceCommit=$commit; version=$version; runtimeIncluded=$false; files=$records }
    $archive = Join-Path $packages "ScreenPrompt-$version-win-x64.zip"
    $victim = Join-Path $candidate 'capture\ScreenRecorderLib.xml'
    $victimText = [IO.File]::ReadAllText($victim)
    $package = { & (Join-Path $scripts 'Package.ps1') -ApplicationDirectory 'artifacts\candidate\win-x64' -Version $version }
    $faults = [ordered]@{
        'avbrott' = { param($path) if ($path -eq $victim) { Remove-Item -LiteralPath $victim } }
        'andrat-innehall' = { param($path) if ($path -eq $victim) { [IO.File]::WriteAllText($victim, 'ändrad efter kontrollen') } }
        'fel-efter-kontroll' = { param($path) if ($path -like '*.zip*') { throw 'Avsiktligt fel.' } }
    }
    foreach ($name in $faults.Keys) {
        $AfterHash = $faults[$name]
        $failure = Get-Failure $package
        $AfterHash = $null
        [IO.File]::WriteAllText($victim, $victimText)
        Check "package.$name" ($failure -ne '' -and (Get-PackageNames) -eq '') "Fel: '$failure'. Kvar: $(Get-PackageNames)"
        if (Test-Path -LiteralPath $packages) { Remove-Item -LiteralPath $packages -Recurse -Force }
    }
    $AfterHash = { param($path) if ($path -like '*.zip*') { [IO.File]::WriteAllText($archive, 'någon annans fil') } }
    $failure = Get-Failure $package
    $AfterHash = $null
    Check 'package.upptaget-namn' ($failure -ne '' -and (Get-PackageNames) -eq (Split-Path -Leaf $archive) -and [IO.File]::ReadAllText($archive) -eq 'någon annans fil') "Fel: '$failure'. Kvar: $(Get-PackageNames)"
    if (Test-Path -LiteralPath $packages) { Remove-Item -LiteralPath $packages -Recurse -Force }
    $failure = Get-Failure $package
    Check 'package.klart' ($failure -eq '' -and (Get-PackageNames) -eq "manifest-$version.json, ScreenPrompt-$version-win-x64.zip") "Fel: '$failure'. Kvar: $(Get-PackageNames)"
    if ($failure -eq '') {
        $manifest = Get-Content -LiteralPath (Join-Path $packages "manifest-$version.json") -Raw -Encoding UTF8 | ConvertFrom-Json
        Check 'package.manifest' ($manifest.archive -eq $archive -and $manifest.archiveSha256 -eq (Get-ScreenPromptSha256 $archive)) $manifest.archive
    }
    if (Test-Path -LiteralPath $packages) { Remove-Item -LiteralPath $packages -Recurse -Force }

    foreach ($relative in @('web/index.html','web/styles.css','web/app.mjs','web/lib/annotations.mjs','web/lib/capture.mjs','web/lib/domain.mjs','web/lib/export.mjs','web/lib/media.mjs','web/lib/review.mjs','web/lib/storage.mjs','web/lib/zip.mjs','web/fonts/Barlow-Regular.woff2','web/fonts/Barlow-SemiBold.woff2','web/fonts/Barlow-Bold.woff2','web/fonts/BigShouldersText-SemiBold.woff2','web/fonts/BigShouldersText-Bold.woff2','web/fonts/OFL-Barlow.txt','web/fonts/OFL-BigShoulders.txt','docs/WEBBVERSION.md')) {
        $path = Join-Path $sandbox $relative
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
        Copy-Item -LiteralPath (Join-Path $projectRoot $relative) -Destination $path
    }
    $webName = "ScreenPrompt-$version-web"
    $packageWeb = { & (Join-Path $scripts 'Package-Web.ps1') -Version "$version-web" }
    $webCopy = [IO.Path]::GetFullPath((Join-Path $packages "$webName/web/app.mjs"))
    $faults = [ordered]@{
        'avbrott' = { param($path) if ([IO.Path]::GetFullPath($path) -eq $webCopy) { Remove-Item -LiteralPath $webCopy } }
        'andrat-innehall' = { param($path) if ([IO.Path]::GetFullPath($path) -eq $webCopy) { [IO.File]::WriteAllText($webCopy, 'ändrad efter kontrollen') } }
        'fel-efter-kontroll' = { param($path) if ($path -like '*.zip*') { throw 'Avsiktligt fel.' } }
    }
    foreach ($name in $faults.Keys) {
        $AfterHash = $faults[$name]
        $failure = Get-Failure $packageWeb
        $AfterHash = $null
        Check "package-web.$name" ($failure -ne '' -and (Get-PackageNames) -eq '') "Fel: '$failure'. Kvar: $(Get-PackageNames)"
        if (Test-Path -LiteralPath $packages) { Remove-Item -LiteralPath $packages -Recurse -Force }
    }
    $failure = Get-Failure $packageWeb
    Check 'package-web.klart' ($failure -eq '' -and (Get-PackageNames) -eq "$webName, $webName.receipt.json, $webName.zip, $webName-extracted") "Fel: '$failure'. Kvar: $(Get-PackageNames)"
    if ($failure -eq '') {
        $receipt = Get-Content -LiteralPath (Join-Path $packages "$webName.receipt.json") -Raw -Encoding UTF8 | ConvertFrom-Json
        Check 'package-web.kvitto' ([IO.Path]::GetFileName($receipt.zip) -eq "$webName.zip" -and $receipt.zipSha256 -eq (Get-ScreenPromptSha256 (Join-Path $packages "$webName.zip"))) $receipt.zip
    }
} finally {
    $env:SCREENPROMPT_STUB_ROOT = $previousStubRoot
    if (Test-Path -LiteralPath $sandbox) { Remove-Item -LiteralPath $sandbox -Recurse -Force }
}
if ($failures.Count) { throw "Skriptproven misslyckades: $($failures -join ', ')" }
Write-Output 'Alla skriptprov godkända.'
