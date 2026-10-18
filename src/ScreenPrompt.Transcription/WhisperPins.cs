namespace ScreenPrompt.Transcription;

public sealed record RuntimeFile(string Name, long Bytes, string Sha256);

public static class WhisperPins
{
    public const string Version = "1.9.2";
    public const string ModelName = "ggml-base-q5_1.bin";
    public const long ModelBytes = 59_707_625;
    public const string ModelSha256 = "422f1ae452ade6f30a004d7e5c6a43195e4433bc370bf23fac9cc591f01a8898";
    public const long ArchiveBytes = 8_194_445;
    public const string ArchiveSha256 = "49dcc16de826f20bd53d44f947a1ae49dfa81f86cad67a64d80820cb192d674a";
    public static readonly Uri RuntimeUrl = new("https://github.com/ggml-org/whisper.cpp/releases/download/v1.9.2/whisper-bin-x64.zip");
    public static readonly Uri ModelUrl = new("https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-base-q5_1.bin");
    // Only these CPU files may be installed from the digest-verified release archive.
    public static IReadOnlyList<RuntimeFile> RuntimeFiles { get; } = Array.AsReadOnly(new[]
    {
        new RuntimeFile("whisper-cli.exe", 479232, "95e3c0b0e778ad9499eb0125f97c1dcf437dd9eb4ea77050b043574f93c2631d"),
        new RuntimeFile("whisper.dll", 1368064, "792fc523c7ad16e6b9c348e30ad5e5f591165cbcf6a80ca8d0db02a38ce3eea2"),
        new RuntimeFile("ggml.dll", 67584, "894c6237ee7849843213906a2b6a0b371aaa6234048d465f206d910ae846fafb"),
        new RuntimeFile("ggml-base.dll", 666624, "1482359d921b4c1b183d49db1d770f9b5e90d86a618b8b648d4845c2471ad6b0"),
        new RuntimeFile("ggml-cpu-alderlake.dll", 809984, "d1c5411561361f7ce71ff8455ecf01f666f581b0608fa91a1dfe7d3fd6a25bd1"),
        new RuntimeFile("ggml-cpu-cannonlake.dll", 853504, "2ef36f05fa252ff4fdcb8d42ebce1ceba4f3d3de12b93bed15bdee6237dccd63"),
        new RuntimeFile("ggml-cpu-cascadelake.dll", 850944, "505899aaf3f99c5d714361640f561458ea97f8a09eb0614568a66bead2115cb0"),
        new RuntimeFile("ggml-cpu-haswell.dll", 811008, "f8cf2f35a06498d783d77fde42004dd54d2f8236b0d42ac323b94bba65a603c4"),
        new RuntimeFile("ggml-cpu-icelake.dll", 850944, "78ad143ee2e674d037b4840ef33b5748a0659762a26e0ae2b621c4f9451cbde8"),
        new RuntimeFile("ggml-cpu-sandybridge.dll", 803328, "ee47db7dc40fb30eca73e62a05306059c2c3c42aecddf2e8d6ad7e530069b815"),
        new RuntimeFile("ggml-cpu-skylakex.dll", 852992, "164e2793897944a43ee071ce6c0b09018088bdf4dd8b14ac0755c58849cf8c50"),
        new RuntimeFile("ggml-cpu-sse42.dll", 790016, "7318a9a3b95a85b2453c437b274412bbbae89e5ecdf5babb19b99edc06ded063"),
        new RuntimeFile("ggml-cpu-x64.dll", 794112, "af0f1c2f28ff9e3f472481dd969907bda85fa39d4fde17617d4bb0b389301b60"),
    });
    public const string EngineLicense = "MIT License\n\nCopyright (c) 2023-2026 The ggml authors\n\n" + MitBody;
    public const string ModelLicense = "MIT License\n\nCopyright (c) 2022 OpenAI\n\n" + MitBody;
    private const string MitBody = "Permission is hereby granted, free of charge, to any person obtaining a copy\n" +
        "of this software and associated documentation files (the \"Software\"), to deal\n" +
        "in the Software without restriction, including without limitation the rights\n" +
        "to use, copy, modify, merge, publish, distribute, sublicense, and/or sell\n" +
        "copies of the Software, and to permit persons to whom the Software is\n" +
        "furnished to do so, subject to the following conditions:\n\n" +
        "The above copyright notice and this permission notice shall be included in all\n" +
        "copies or substantial portions of the Software.\n\n" +
        "THE SOFTWARE IS PROVIDED \"AS IS\", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR\n" +
        "IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,\n" +
        "FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE\n" +
        "AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER\n" +
        "LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,\n" +
        "OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE\n" +
        "SOFTWARE.\n";
}
