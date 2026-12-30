function Get-ScreenPromptSha256([string]$LiteralPath) {
    $algorithm = [Security.Cryptography.SHA256]::Create()
    $inputStream = [IO.File]::OpenRead($LiteralPath)
    try { return [BitConverter]::ToString($algorithm.ComputeHash($inputStream)).Replace('-', '') }
    finally { $inputStream.Dispose(); $algorithm.Dispose() }
}
# Called from finally after a failed or interrupted packaging run; a cleanup error must not hide the original error.
function Remove-UnfinishedPackage([string[]]$Paths) {
    foreach ($path in $Paths) {
        try { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Recurse -Force } }
        catch { Write-Warning "Unfinished package file must be removed manually: $path ($($_.Exception.Message))" }
    }
}
