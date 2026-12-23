namespace Prima.Core.Gpu
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.IO.Compression;
    using System.Linq;
    using System.Net;
    using System.Net.Http;
    using System.Net.Http.Headers;
    using System.Security.Cryptography;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Downloads, checks and installs a GPU support pack, and removes it again.
    /// </summary>
    /// <remarks>
    /// The download resumes where it stopped, after a dropped connection or a cancelled install. The archive must
    /// match the pack's SHA-256 before anything is extracted. Only libtorch's shared libraries are extracted, into a
    /// temporary folder that is renamed into place with the manifest last, so an unfinished install is never used.
    /// </remarks>
    public sealed class GpuPackInstaller
    {
        private const int _BufferSize = 1 << 20;
        private const int _Attempts = 6;
        private const long _SpareBytes = 256L * 1024 * 1024;
        private static readonly TimeSpan _ReportEvery = TimeSpan.FromMilliseconds(250);
        private static readonly Regex _LinuxLibrary = new Regex(@"\.so(\.\d+)*$", RegexOptions.CultureInvariant | RegexOptions.Compiled);
        private static readonly string[] _Unwanted = new string[] { "test", "python", "backend_with_compiler", "nnapi_backend", "aoti_custom_ops" };

        private readonly GpuPackInfo _Pack;
        private readonly string _Root;
        private readonly HttpClient? _Client;

        /// <summary>
        /// Initializes a new instance of the <see cref="GpuPackInstaller"/> class.
        /// </summary>
        /// <param name="pack">The pack.</param>
        /// <param name="root">The folder packs are installed in, normally <see cref="GpuSupport.Root"/>.</param>
        /// <param name="client">The HTTP client to download with, or null for one of its own.</param>
        public GpuPackInstaller(GpuPackInfo pack, string root, HttpClient? client = null)
        {
            _Pack = pack ?? throw new ArgumentNullException(nameof(pack));
            if (string.IsNullOrWhiteSpace(root)) throw new ArgumentNullException(nameof(root));
            _Root = Path.GetFullPath(root);
            _Client = client;
        }

        /// <summary>The folder the pack is installed in.</summary>
        public string Folder
        {
            get { return Path.Combine(_Root, _Pack.FolderName); }
        }

        /// <summary>Whether the pack is fully installed.</summary>
        public bool IsInstalled
        {
            get
            {
                GpuPackManifest? manifest = GpuPackManifest.Read(Folder);
                return manifest != null && manifest.Matches(_Pack);
            }
        }

        private string DownloadFolder
        {
            get { return Path.Combine(_Root, "download"); }
        }

        private string PartialArchive
        {
            get { return Path.Combine(DownloadFolder, _Pack.ArchiveName + ".partial"); }
        }

        /// <summary>
        /// Tells whether a file in the archive is one of the libraries to install.
        /// </summary>
        /// <param name="entryName">The file's path in the archive, such as libtorch/lib/libtorch_cuda.so.</param>
        /// <param name="windows">True for a Windows pack.</param>
        /// <returns>True for a shared library directly in libtorch/lib, other than tests and the Python binding.</returns>
        public static bool IsWanted(string entryName, bool windows)
        {
            if (entryName == null) throw new ArgumentNullException(nameof(entryName));
            const string prefix = "libtorch/lib/";
            string normalized = entryName.Replace('\\', '/');
            if (!normalized.StartsWith(prefix, StringComparison.Ordinal)) return false;
            string name = normalized.Substring(prefix.Length);
            if (name.Length == 0 || name.Contains('/', StringComparison.Ordinal)) return false;
            string lower = name.ToLowerInvariant();
            foreach (string unwanted in _Unwanted)
            {
                if (lower.Contains(unwanted, StringComparison.Ordinal)) return false;
            }

            return windows ? lower.EndsWith(".dll", StringComparison.Ordinal) : _LinuxLibrary.IsMatch(lower);
        }

        /// <summary>
        /// Installs the pack. Does nothing when it is already installed.
        /// </summary>
        /// <param name="progress">Receives progress, or null.</param>
        /// <param name="token">Cancels the install; the download resumes next time.</param>
        /// <returns>A task that completes when the pack is installed.</returns>
        /// <exception cref="GpuPackException">The disk is too full, the download failed, or it does not match.</exception>
        public async Task InstallAsync(IProgress<GpuPackProgress>? progress, CancellationToken token)
        {
            if (IsInstalled)
            {
                progress?.Report(new GpuPackProgress(GpuPackStage.Done, 1, 1, 0));
                return;
            }

            progress?.Report(new GpuPackProgress(GpuPackStage.Checking, 0, 0, 0));
            Directory.CreateDirectory(DownloadFolder);
            long have = File.Exists(PartialArchive) ? new FileInfo(PartialArchive).Length : 0;
            if (have > _Pack.DownloadBytes)
            {
                File.Delete(PartialArchive);
                have = 0;
            }

            RequireFreeSpace(_Pack.DownloadBytes - have + _Pack.InstalledBytes + _SpareBytes);

            if (have < _Pack.DownloadBytes)
            {
                await DownloadAsync(progress, token).ConfigureAwait(false);
            }

            await VerifyAsync(progress, token).ConfigureAwait(false);
            await Task.Run(() => Extract(progress, token), token).ConfigureAwait(false);
            File.Delete(PartialArchive);
            DeleteIfEmpty(DownloadFolder);
            progress?.Report(new GpuPackProgress(GpuPackStage.Done, 1, 1, 0));
        }

        /// <summary>
        /// Removes the pack and any unfinished download of it.
        /// </summary>
        /// <returns>The bytes freed.</returns>
        public long Remove()
        {
            long freed = 0;
            foreach (string folder in new string[] { Folder, Folder + ".partial" })
            {
                if (!Directory.Exists(folder)) continue;
                foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                {
                    freed += new FileInfo(file).Length;
                }

                Directory.Delete(folder, true);
            }

            if (File.Exists(PartialArchive))
            {
                freed += new FileInfo(PartialArchive).Length;
                File.Delete(PartialArchive);
            }

            DeleteIfEmpty(DownloadFolder);
            DeleteIfEmpty(_Root);
            return freed;
        }

        private static void DeleteIfEmpty(string folder)
        {
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
            {
                Directory.Delete(folder);
            }
        }

        private static bool IsLocal(string source)
        {
            return !source.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !source.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
        }

        private void RequireFreeSpace(long needed)
        {
            long? free = FreeSpace(_Root);
            if (free.HasValue && free.Value < needed)
            {
                throw new GpuPackException(
                    "GPU support needs " + GpuSupport.FormatBytes(needed) + " of free disk space in " + _Root + " while it installs ("
                    + GpuSupport.FormatBytes(_Pack.InstalledBytes) + " once installed), but there is " + GpuSupport.FormatBytes(free.Value)
                    + ". Free some space, or set " + GpuSupport.FolderVariable + " to a folder on another drive.");
            }
        }

        private static long? FreeSpace(string path)
        {
            try
            {
                string full = Path.GetFullPath(path);
                DriveInfo? best = null;
                foreach (DriveInfo drive in DriveInfo.GetDrives())
                {
                    string rootPath = drive.RootDirectory.FullName;
                    bool under = full.StartsWith(rootPath, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
                    if (under && drive.IsReady && (best == null || rootPath.Length > best.RootDirectory.FullName.Length)) best = drive;
                }

                return best?.AvailableFreeSpace;
            }
            catch (IOException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }

        private async Task DownloadAsync(IProgress<GpuPackProgress>? progress, CancellationToken token)
        {
            if (IsLocal(_Pack.Url))
            {
                await CopyLocalAsync(progress, token).ConfigureAwait(false);
                return;
            }

            HttpClient client = _Client ?? CreateClient();
            try
            {
                for (int attempt = 1; ; attempt++)
                {
                    try
                    {
                        await DownloadOnceAsync(client, progress, token).ConfigureAwait(false);
                        return;
                    }
                    catch (Exception ex) when ((ex is HttpRequestException || ex is IOException) && !token.IsCancellationRequested && attempt < _Attempts)
                    {
                        // Wait, then resume from what has arrived.
                        await Task.Delay(TimeSpan.FromSeconds(Math.Min(30, 2 << attempt)), token).ConfigureAwait(false);
                    }
                    catch (Exception ex) when ((ex is HttpRequestException || ex is IOException) && !token.IsCancellationRequested)
                    {
                        throw new GpuPackException("The GPU support download from " + _Pack.Url + " failed: " + ex.Message + ". Run the install again to resume it.", ex);
                    }
                }
            }
            finally
            {
                if (_Client == null) client.Dispose();
            }
        }

        private static HttpClient CreateClient()
        {
            HttpClient client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Prima", typeof(GpuPackInstaller).Assembly.GetName().Version?.ToString(3) ?? "0"));
            return client;
        }

        private async Task DownloadOnceAsync(HttpClient client, IProgress<GpuPackProgress>? progress, CancellationToken token)
        {
            long have = File.Exists(PartialArchive) ? new FileInfo(PartialArchive).Length : 0;
            if (have >= _Pack.DownloadBytes) return;

            using (HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Get, _Pack.Url))
            {
                if (have > 0) request.Headers.Range = new RangeHeaderValue(have, null);
                using (HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false))
                {
                    if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable) return;
                    if (!response.IsSuccessStatusCode)
                    {
                        throw new GpuPackException("The GPU support download from " + _Pack.Url + " failed: the server answered " + (int)response.StatusCode + " " + response.ReasonPhrase + ".");
                    }

                    // A server that ignores the range sends the whole file again.
                    bool resume = response.StatusCode == HttpStatusCode.PartialContent;
                    if (!resume) have = 0;
                    using (Stream source = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false))
                    using (FileStream target = new FileStream(PartialArchive, resume ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, _BufferSize, true))
                    {
                        await CopyAsync(source, target, have, progress, token).ConfigureAwait(false);
                    }
                }
            }

            long got = new FileInfo(PartialArchive).Length;
            if (got < _Pack.DownloadBytes)
            {
                throw new IOException("The connection closed after " + GpuSupport.FormatBytes(got) + " of " + GpuSupport.FormatBytes(_Pack.DownloadBytes) + ".");
            }
        }

        private async Task CopyLocalAsync(IProgress<GpuPackProgress>? progress, CancellationToken token)
        {
            string path = _Pack.Url.StartsWith("file://", StringComparison.OrdinalIgnoreCase) ? new Uri(_Pack.Url).LocalPath : _Pack.Url;
            if (!File.Exists(path))
            {
                throw new GpuPackException("The GPU support archive " + path + " (from " + GpuSupport.SourceVariable + ") does not exist.");
            }

            using (FileStream source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, _BufferSize, true))
            using (FileStream target = new FileStream(PartialArchive, FileMode.Create, FileAccess.Write, FileShare.None, _BufferSize, true))
            {
                await CopyAsync(source, target, 0, progress, token).ConfigureAwait(false);
            }
        }

        private async Task CopyAsync(Stream source, Stream target, long start, IProgress<GpuPackProgress>? progress, CancellationToken token)
        {
            byte[] buffer = new byte[_BufferSize];
            long done = start;
            Stopwatch clock = Stopwatch.StartNew();
            TimeSpan lastReport = TimeSpan.Zero;
            long sinceStart = 0;
            while (true)
            {
                int read = await source.ReadAsync(buffer.AsMemory(0, buffer.Length), token).ConfigureAwait(false);
                if (read == 0) break;
                await target.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                done += read;
                sinceStart += read;
                if (done > _Pack.DownloadBytes)
                {
                    throw new GpuPackException("The GPU support download is larger than expected, so it is not the file Prima was built for. It was not installed.");
                }

                if (progress != null && clock.Elapsed - lastReport >= _ReportEvery)
                {
                    lastReport = clock.Elapsed;
                    double speed = sinceStart / Math.Max(0.001, clock.Elapsed.TotalSeconds);
                    progress.Report(new GpuPackProgress(GpuPackStage.Downloading, done, _Pack.DownloadBytes, speed));
                }
            }

            progress?.Report(new GpuPackProgress(GpuPackStage.Downloading, done, _Pack.DownloadBytes, 0));
        }

        private async Task VerifyAsync(IProgress<GpuPackProgress>? progress, CancellationToken token)
        {
            string actual;
            using (FileStream file = new FileStream(PartialArchive, FileMode.Open, FileAccess.Read, FileShare.Read, _BufferSize, true))
            using (IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                progress?.Report(new GpuPackProgress(GpuPackStage.Verifying, 0, file.Length, 0));
                byte[] buffer = new byte[_BufferSize];
                long done = 0;
                Stopwatch clock = Stopwatch.StartNew();
                TimeSpan lastReport = TimeSpan.Zero;
                while (true)
                {
                    int read = await file.ReadAsync(buffer.AsMemory(0, buffer.Length), token).ConfigureAwait(false);
                    if (read == 0) break;
                    hash.AppendData(buffer, 0, read);
                    done += read;
                    if (progress != null && clock.Elapsed - lastReport >= _ReportEvery)
                    {
                        lastReport = clock.Elapsed;
                        progress.Report(new GpuPackProgress(GpuPackStage.Verifying, done, file.Length, 0));
                    }
                }

                actual = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
            }

            if (!string.Equals(actual, _Pack.Sha256, StringComparison.Ordinal))
            {
                File.Delete(PartialArchive);
                throw new GpuPackException(
                    "The GPU support download does not match the file Prima was built for (SHA-256 " + actual + ", expected " + _Pack.Sha256
                    + "), so it was not installed. It may have been damaged on the way; run the install again to download it again.");
            }
        }

        private void Extract(IProgress<GpuPackProgress>? progress, CancellationToken token)
        {
            string staging = Folder + ".partial";
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            Directory.CreateDirectory(staging);

            int files = 0;
            long bytes = 0;
            using (ZipArchive archive = ZipFile.OpenRead(PartialArchive))
            {
                List<ZipArchiveEntry> wanted = new List<ZipArchiveEntry>();
                long total = 0;
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    if (!IsWanted(entry.FullName, _Pack.IsWindows)) continue;
                    wanted.Add(entry);
                    total += entry.Length;
                }

                if (wanted.Count == 0)
                {
                    throw new GpuPackException("The GPU support archive holds no libtorch libraries, so it was not installed.");
                }

                byte[] buffer = new byte[_BufferSize];
                Stopwatch clock = Stopwatch.StartNew();
                TimeSpan lastReport = TimeSpan.Zero;
                progress?.Report(new GpuPackProgress(GpuPackStage.Extracting, 0, total, 0));
                foreach (ZipArchiveEntry entry in wanted)
                {
                    token.ThrowIfCancellationRequested();
                    using (Stream source = entry.Open())
                    using (FileStream target = new FileStream(Path.Combine(staging, entry.Name), FileMode.Create, FileAccess.Write, FileShare.None, _BufferSize))
                    {
                        int read;
                        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            token.ThrowIfCancellationRequested();
                            target.Write(buffer, 0, read);
                            bytes += read;
                            if (progress != null && clock.Elapsed - lastReport >= _ReportEvery)
                            {
                                lastReport = clock.Elapsed;
                                progress.Report(new GpuPackProgress(GpuPackStage.Extracting, bytes, total, 0));
                            }
                        }
                    }

                    files++;
                }

                progress?.Report(new GpuPackProgress(GpuPackStage.Extracting, bytes, total, 0));
            }

            GpuPackManifest manifest = new GpuPackManifest
            {
                Runtime = _Pack.Runtime,
                Libtorch = _Pack.LibtorchVersion,
                Cuda = _Pack.CudaVersion,
                Sha256 = _Pack.Sha256,
                Files = files,
                Bytes = bytes,
                InstalledUtc = DateTime.UtcNow
            };
            manifest.Write(staging);

            if (Directory.Exists(Folder)) Directory.Delete(Folder, true);
            Directory.Move(staging, Folder);
        }
    }
}
