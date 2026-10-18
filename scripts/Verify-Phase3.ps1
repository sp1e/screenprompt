# Compatibility entrypoint; historical phase 3 reports are never overwritten.
param(
    [string]$ApplicationDirectory = 'artifacts\candidate-1.0\win-x64',
    [string]$ReportDirectory = 'artifacts\verification\phase3-rerun',
    [string]$VideoSource = 'artifacts\verification\samples\video-probe.mp4',
    [string]$SpeechSource = 'artifacts\verification\phase3-research\generic-english.wav',
    [string]$RuntimeDirectory, [string]$ModelPath = 'artifacts\dependencies\models\ggml-base-q5_1.bin',
    [string]$DependencyPinsPath,
    [string]$Only, [switch]$Summarize, [switch]$Preflight
)
$PSBoundParameters['ApplicationDirectory'] = $ApplicationDirectory
$PSBoundParameters['ReportDirectory'] = $ReportDirectory
& (Join-Path $PSScriptRoot 'Verify-Release.ps1') @PSBoundParameters
