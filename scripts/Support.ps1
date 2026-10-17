function Get-ScreenPromptSha256([string]$LiteralPath) {
    $algorithm = [Security.Cryptography.SHA256]::Create()
    $inputStream = [IO.File]::OpenRead($LiteralPath)
    try { return [BitConverter]::ToString($algorithm.ComputeHash($inputStream)).Replace('-', '') }
    finally { $inputStream.Dispose(); $algorithm.Dispose() }
}
