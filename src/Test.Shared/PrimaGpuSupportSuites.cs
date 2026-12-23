namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.IO.Compression;
    using System.Linq;
    using System.Net;
    using System.Net.Sockets;
    using System.Reflection;
    using System.Security.Cryptography;
    using System.Text;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;
    using Prima.Core.Gpu;
    using Prima.Tui;
    using Touchstone.Core;

    /// <summary>
    /// NVIDIA GPU support for the Windows and Linux x64 installers: the pinned PyTorch downloads, which files are
    /// kept, the install folder's record, and installing from a small stand-in archive, from a file and over HTTP
    /// with a resumed download. Nothing here downloads the real pack.
    /// </summary>
    public static class PrimaGpuSupportSuites
    {
        private const string _SuiteId = "GpuSupport";

        /// <summary>
        /// Creates the suite.
        /// </summary>
        /// <returns>The suite.</returns>
        public static TestSuiteDescriptor GpuSupportSuite()
        {
            return new TestSuiteDescriptor(
                suiteId: _SuiteId,
                displayName: "GPU support download",
                cases: new List<TestCaseDescriptor>
                {
                    TuiCase.Plain(_SuiteId, "CatalogIsPinned", "Each pack is PyTorch's own CUDA libtorch, pinned by checksum, and matches the libtorch Prima is built with", () =>
                    {
                        string props = Embedded("TorchSharp.props");
                        Match version = Regex.Match(props, "<LibTorchVersion>([^<]+)</LibTorchVersion>");
                        TestAssertion.True(version.Success, "eng/TorchSharp.props has no LibTorchVersion.");
                        TestAssertion.Equal(version.Groups[1].Value, GpuPackCatalog.LibtorchVersion, "GPU support must be the same libtorch version TorchSharp is built against.");
                        TestAssertion.Equal(2, GpuPackCatalog.All.Count, "There should be a Windows and a Linux pack.");
                        foreach (GpuPackInfo pack in GpuPackCatalog.All)
                        {
                            TestAssertion.True(Regex.IsMatch(pack.Sha256, "^[0-9a-f]{64}$"), pack.Runtime + ": the checksum is not a SHA-256.");
                            TestAssertion.True(pack.Url.StartsWith("https://download.pytorch.org/libtorch/cu", StringComparison.Ordinal), pack.Runtime + ": the download is not PyTorch's.");
                            TestAssertion.True(pack.Url.Contains(GpuPackCatalog.LibtorchVersion + "%2Bcu" + GpuPackCatalog.CudaVersion.Replace(".", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal), pack.Runtime + ": the URL is for another version.");
                            TestAssertion.True(pack.DownloadBytes > 1_000_000_000L && pack.InstalledBytes > pack.DownloadBytes, pack.Runtime + ": the sizes are wrong.");
                            TestAssertion.Equal("libtorch-" + GpuPackCatalog.LibtorchVersion + "-cu128-" + pack.Runtime, pack.FolderName, "The folder name is wrong.");
                        }

                        TestAssertion.True(GpuPackCatalog.For("win-x64")!.IsWindows, "The Windows pack is not a Windows pack.");
                        TestAssertion.False(GpuPackCatalog.For("linux-x64")!.IsWindows, "The Linux pack is a Windows pack.");
                        TestAssertion.True(GpuPackCatalog.For("win-arm64") == null && GpuPackCatalog.For("linux-arm64") == null && GpuPackCatalog.For("osx-arm64") == null, "PyTorch has no CUDA libtorch for ARM64 or macOS.");
                    }),

                    TuiCase.Plain(_SuiteId, "KeepsOnlyLibraries", "Only the shared libraries in libtorch/lib are installed, without tests or the Python binding", () =>
                    {
                        TestAssertion.True(GpuPackInstaller.IsWanted("libtorch/lib/libtorch_cuda.so", false), "libtorch_cuda.so is left out.");
                        TestAssertion.True(GpuPackInstaller.IsWanted("libtorch/lib/libcudnn_graph.so.9", false), "A versioned .so is left out.");
                        TestAssertion.True(GpuPackInstaller.IsWanted("libtorch/lib/libcublas-031ce6c2.so.12", false), "A hashed .so is left out.");
                        TestAssertion.True(GpuPackInstaller.IsWanted("libtorch/lib/torch_cuda.dll", true), "torch_cuda.dll is left out.");
                        TestAssertion.True(GpuPackInstaller.IsWanted("libtorch\\lib\\cudnn64_9.dll", true), "A Windows path is not understood.");
                        TestAssertion.False(GpuPackInstaller.IsWanted("libtorch/lib/torch_cuda.lib", true), "Import libraries are not needed.");
                        TestAssertion.False(GpuPackInstaller.IsWanted("libtorch/lib/torch_cuda.dll", false), "A DLL is kept on Linux.");
                        TestAssertion.False(GpuPackInstaller.IsWanted("libtorch/lib/libtorch_python.so", false), "The Python binding is kept.");
                        TestAssertion.False(GpuPackInstaller.IsWanted("libtorch/lib/libbackend_with_compiler.so", false), "A test library is kept.");
                        TestAssertion.False(GpuPackInstaller.IsWanted("libtorch/lib/libjitbackend_test.so", false), "A test library is kept.");
                        TestAssertion.False(GpuPackInstaller.IsWanted("libtorch/include/torch/torch.h", false), "Headers are kept.");
                        TestAssertion.False(GpuPackInstaller.IsWanted("libtorch/lib/sub/libx.so", false), "Files in subfolders are kept.");
                        TestAssertion.False(GpuPackInstaller.IsWanted("libtorch/lib/libc10.so.txt", false), "A name that only contains .so is kept.");
                    }),

                    TuiCase.Folder(_SuiteId, "ManifestRoundTrip", "The install record is read back and matches only the same pack", (folder, token) =>
                    {
                        GpuPackInfo pack = GpuPackCatalog.LinuxX64;
                        TestAssertion.True(GpuPackManifest.Read(folder) == null, "An empty folder has a record.");
                        new GpuPackManifest { Runtime = pack.Runtime, Libtorch = pack.LibtorchVersion, Cuda = pack.CudaVersion, Sha256 = pack.Sha256, Files = 3, Bytes = 42, InstalledUtc = DateTime.UtcNow }.Write(folder);
                        GpuPackManifest read = TestAssertion.NotNull(GpuPackManifest.Read(folder), "The record was not read back.");
                        TestAssertion.True(read.Matches(pack), "The record does not match its own pack.");
                        TestAssertion.Equal(42L, read.Bytes, "The size was not kept.");
                        TestAssertion.False(read.Matches(GpuPackCatalog.WindowsX64), "The record matches another runtime.");
                        TestAssertion.False(read.Matches(WithSha(pack, new string('0', 64))), "The record matches another download.");
                        File.WriteAllText(Path.Combine(folder, GpuPackManifest.FileName), "{ not json");
                        TestAssertion.True(GpuPackManifest.Read(folder) == null, "A damaged record should read as no record.");
                    }),

                    TuiCase.Plain(_SuiteId, "ProgressText", "Progress reads as a short sentence", () =>
                    {
                        TestAssertion.Equal("Downloading 1.2 of 2.9 GB (48 MB/s)", new GpuPackProgress(GpuPackStage.Downloading, 1_200_000_000L, 2_900_000_000L, 48_000_000).ToString(), "The download text is wrong.");
                        TestAssertion.Equal("Checking the download (50%)", new GpuPackProgress(GpuPackStage.Verifying, 5, 10, 0).ToString(), "The check text is wrong.");
                        TestAssertion.Equal(0.5, new GpuPackProgress(GpuPackStage.Extracting, 5, 10, 0).Fraction, "The fraction is wrong.");
                        TestAssertion.Equal(0.0, new GpuPackProgress(GpuPackStage.Checking, 0, 0, 0).Fraction, "An unknown total should be no progress.");
                        TestAssertion.Equal("2.9 GB", GpuSupport.FormatBytes(2_919_031_116L), "The size text is wrong.");
                        TestAssertion.Equal("256 MB", GpuSupport.FormatBytes(256_000_000L), "The size text is wrong.");
                    }),

                    Async("InstallFromFile", "Installs from a local archive, keeps only the libraries, and removes cleanly", async (folder, token) =>
                    {
                        string archive = Path.Combine(folder, "pack.zip");
                        GpuPackInfo pack = FakePack(archive, archive);
                        GpuPackInstaller installer = new GpuPackInstaller(pack, Path.Combine(folder, "gpu"));
                        List<GpuPackStage> stages = new List<GpuPackStage>();
                        await installer.InstallAsync(new ImmediateProgress<GpuPackProgress>(value => stages.Add(value.Stage)), token).ConfigureAwait(false);

                        TestAssertion.True(installer.IsInstalled, "The pack is not installed.");
                        string[] files = Directory.GetFiles(installer.Folder).Select(Path.GetFileName).OrderBy(name => name, StringComparer.Ordinal).ToArray()!;
                        TestAssertion.Equal("libc10.so.2,libtorch_cpu.so,libtorch_cuda.so," + GpuPackManifest.FileName, string.Join(",", files), "The wrong files were installed.");
                        TestAssertion.Equal("cuda", File.ReadAllText(Path.Combine(installer.Folder, "libtorch_cuda.so")), "A library's contents changed.");
                        TestAssertion.Contains(GpuPackStage.Verifying, stages, "The download was not checked.");
                        TestAssertion.Contains(GpuPackStage.Extracting, stages, "Extraction was not reported.");
                        TestAssertion.Equal(GpuPackStage.Done, stages.Last(), "The last step is not Done.");
                        TestAssertion.False(Directory.Exists(installer.Folder + ".partial"), "The staging folder was left behind.");
                        TestAssertion.False(Directory.Exists(Path.Combine(folder, "gpu", "download")), "The download was left behind.");
                        TestAssertion.Equal(3, GpuPackManifest.Read(installer.Folder)!.Files, "The record counts the wrong files.");

                        stages.Clear();
                        await installer.InstallAsync(new ImmediateProgress<GpuPackProgress>(value => stages.Add(value.Stage)), token).ConfigureAwait(false);
                        TestAssertion.Equal("Done", string.Join(",", stages), "Installing again should do nothing.");

                        long freed = installer.Remove();
                        TestAssertion.True(freed > 0, "Remove freed nothing.");
                        TestAssertion.False(installer.IsInstalled, "The pack is still installed.");
                        TestAssertion.False(Directory.Exists(Path.Combine(folder, "gpu")), "Empty folders were left behind.");
                        TestAssertion.Equal(0L, installer.Remove(), "Removing twice should free nothing.");
                    }),

                    Async("WrongChecksum", "A download that does not match its checksum is refused and deleted", async (folder, token) =>
                    {
                        string archive = Path.Combine(folder, "pack.zip");
                        GpuPackInfo pack = WithSha(FakePack(archive, archive), new string('a', 64));
                        GpuPackInstaller installer = new GpuPackInstaller(pack, Path.Combine(folder, "gpu"));
                        await TestAssertion.ThrowsAsync<GpuPackException>(() => installer.InstallAsync(null, token), "A wrong checksum was accepted.").ConfigureAwait(false);
                        TestAssertion.False(installer.IsInstalled, "A wrong download was installed.");
                        TestAssertion.False(Directory.Exists(installer.Folder), "A wrong download was extracted.");
                        string download = Path.Combine(folder, "gpu", "download");
                        TestAssertion.True(!Directory.Exists(download) || Directory.GetFiles(download).Length == 0, "The wrong download was kept.");

                        GpuPackInstaller missing = new GpuPackInstaller(FakePack(archive, Path.Combine(folder, "nothing.zip")), Path.Combine(folder, "gpu2"));
                        await TestAssertion.ThrowsAsync<GpuPackException>(() => missing.InstallAsync(null, token), "A missing archive did not fail clearly.").ConfigureAwait(false);
                    }),

                    Async("ResumesOverHttp", "Over HTTP, an interrupted download resumes from where it stopped", async (folder, token) =>
                    {
                        string archive = Path.Combine(folder, "pack.zip");
                        GpuPackInfo template = FakePack(archive, archive);
                        byte[] bytes = File.ReadAllBytes(archive);
                        int port = FreePort();
                        string url = "http://127.0.0.1:" + port + "/pack.zip";
                        GpuPackInfo pack = template.WithUrl(url);
                        string root = Path.Combine(folder, "gpu");

                        // Half the archive arrived last time.
                        string download = Path.Combine(root, "download");
                        Directory.CreateDirectory(download);
                        int half = bytes.Length / 2;
                        File.WriteAllBytes(Path.Combine(download, pack.ArchiveName + ".partial"), bytes.AsSpan(0, half).ToArray());

                        List<string> ranges = new List<string>();
                        using (HttpListener listener = new HttpListener())
                        {
                            listener.Prefixes.Add("http://127.0.0.1:" + port + "/");
                            listener.Start();
                            Task server = Task.Run(async () =>
                            {
                                HttpListenerContext context = await listener.GetContextAsync().ConfigureAwait(false);
                                string? range = context.Request.Headers["Range"];
                                lock (ranges) ranges.Add(range ?? string.Empty);
                                int from = 0;
                                Match match = Regex.Match(range ?? string.Empty, "^bytes=(\\d+)-$");
                                if (match.Success)
                                {
                                    from = int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                                    context.Response.StatusCode = 206;
                                    context.Response.Headers["Content-Range"] = "bytes " + from + "-" + (bytes.Length - 1) + "/" + bytes.Length;
                                }

                                context.Response.ContentLength64 = bytes.Length - from;
                                await context.Response.OutputStream.WriteAsync(bytes.AsMemory(from), token).ConfigureAwait(false);
                                context.Response.Close();
                            }, token);

                            using (System.Net.Http.HttpClient client = new System.Net.Http.HttpClient())
                            {
                                GpuPackInstaller installer = new GpuPackInstaller(pack, root, client);
                                await installer.InstallAsync(null, token).ConfigureAwait(false);
                                TestAssertion.True(installer.IsInstalled, "The pack is not installed.");
                            }

                            await server.ConfigureAwait(false);
                        }

                        TestAssertion.Equal("bytes=" + half + "-", ranges.Single(), "The download did not resume where it stopped.");
                    }),

                    TuiCase.Plain(_SuiteId, "StatusHere", "The status and the gpu command work on this computer without downloading anything", () =>
                    {
                        GpuSupportState state = GpuSupport.Check();
                        TestAssertion.False(string.IsNullOrWhiteSpace(GpuSupport.Describe(state)), "The state has no description.");
                        foreach (GpuSupportState each in Enum.GetValues<GpuSupportState>())
                        {
                            string text = GpuSupport.Describe(each);
                            TestAssertion.False(string.IsNullOrWhiteSpace(text) || text.Contains('\u2014', StringComparison.Ordinal), each + " has no plain description.");
                        }

                        if (GpuPackCatalog.CurrentRuntime == null)
                        {
                            TestAssertion.Equal(GpuSupportState.NotApplicable, state, "There is no GPU support to download here.");
                            TestAssertion.True(GpuSupport.Pack == null, "A pack is offered where PyTorch has none.");
                        }

                        StringWriter output = new StringWriter();
                        StringWriter error = new StringWriter();
                        TestAssertion.Equal(0, GpuCommand.RunAsync(new List<string> { "status" }, output, error).GetAwaiter().GetResult(), "prima gpu status failed: " + error);
                        TestAssertion.True(output.ToString().Length > 0, "prima gpu status printed nothing.");
                        TestAssertion.Equal(2, GpuCommand.RunAsync(new List<string> { "bogus" }, new StringWriter(), new StringWriter()).GetAwaiter().GetResult(), "An unknown verb should be a usage error.");
                        TestAssertion.Equal(2, GpuCommand.RunAsync(new List<string> { "status", "extra" }, new StringWriter(), new StringWriter()).GetAwaiter().GetResult(), "An extra argument should be a usage error.");
                        StringWriter help = new StringWriter();
                        TestAssertion.Equal(0, GpuCommand.RunAsync(new List<string> { "--help" }, help, new StringWriter()).GetAwaiter().GetResult(), "--help failed.");
                        TestAssertion.True(help.ToString().Contains("install", StringComparison.Ordinal) && help.ToString().Contains("remove", StringComparison.Ordinal), "The help is missing a command.");
                        TestAssertion.Equal(0, GpuCommand.RunAsync(new List<string> { "status", GpuCommand.PauseOnErrorOption }, new StringWriter(), new StringWriter()).GetAwaiter().GetResult(), "The installer's option was not accepted.");
                    })
                });
        }

        private static TestCaseDescriptor Async(string caseId, string displayName, Func<string, CancellationToken, Task> test)
        {
            return new TestCaseDescriptor(
                suiteId: _SuiteId,
                caseId: caseId,
                displayName: displayName,
                executeAsync: async token =>
                {
                    using (TestPathScope scope = new TestPathScope("prima_gpu"))
                    {
                        await test(scope.PathValue, token).ConfigureAwait(false);
                    }
                });
        }

        /// <summary>
        /// Writes a small archive laid out like PyTorch's, and describes it as a Linux pack.
        /// </summary>
        private static GpuPackInfo FakePack(string archive, string source)
        {
            if (!File.Exists(archive))
            {
                using (ZipArchive zip = ZipFile.Open(archive, ZipArchiveMode.Create))
                {
                    Add(zip, "libtorch/build-version", "2.10.0+cu128");
                    Add(zip, "libtorch/include/torch/torch.h", "header");
                    Add(zip, "libtorch/lib/libtorch_cpu.so", "cpu");
                    Add(zip, "libtorch/lib/libtorch_cuda.so", "cuda");
                    Add(zip, "libtorch/lib/libc10.so.2", "c10");
                    Add(zip, "libtorch/lib/libtorch_python.so", "python");
                    Add(zip, "libtorch/lib/libjitbackend_test.so", "test");
                    Add(zip, "libtorch/share/cmake/Torch/TorchConfig.cmake", "cmake");
                }
            }

            byte[] bytes = File.ReadAllBytes(archive);
            string sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            return new GpuPackInfo("linux-x64", GpuPackCatalog.LibtorchVersion, GpuPackCatalog.CudaVersion, source, sha, bytes.Length, 64);
        }

        private static GpuPackInfo WithSha(GpuPackInfo pack, string sha)
        {
            return new GpuPackInfo(pack.Runtime, pack.LibtorchVersion, pack.CudaVersion, pack.Url, sha, pack.DownloadBytes, pack.InstalledBytes);
        }

        private static void Add(ZipArchive zip, string name, string content)
        {
            ZipArchiveEntry entry = zip.CreateEntry(name);
            using (StreamWriter writer = new StreamWriter(entry.Open(), new UTF8Encoding(false)))
            {
                writer.Write(content);
            }
        }

        private static int FreePort()
        {
            TcpListener probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }

        private static string Embedded(string name)
        {
            Assembly assembly = typeof(PrimaGpuSupportSuites).Assembly;
            using Stream stream = assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException(name + " is not embedded.");
            using StreamReader reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
    }
}
