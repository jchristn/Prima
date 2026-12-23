namespace Prima.Publisher.Publishing
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Security.Cryptography;
    using System.Threading;
    using System.Threading.Tasks;
    using Prima.Publisher.Channels;
    using Prima.Publisher.Manifest;

    /// <summary>
    /// Wraps the .NET build steps every channel starts from: a self-contained, single-file publish per
    /// runtime identifier (the exact invocation mandated by the packaging standard) and a framework-
    /// dependent <c>dotnet pack</c> for .NET-tool artifacts. Every produced artifact gets a SHA-256
    /// checksum that package-manager manifests reference. The argument builders are pure and unit
    /// tested; execution shells out through an injected <see cref="IProcessRunner"/>.
    /// </summary>
    public sealed class PublishService
    {
        private readonly IProcessRunner _runner;

        /// <summary>
        /// Initializes a new instance of the <see cref="PublishService"/> class.
        /// </summary>
        /// <param name="runner">The process runner used to invoke <c>dotnet</c>.</param>
        public PublishService(IProcessRunner runner)
        {
            _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        }

        /// <summary>
        /// Builds the argument list for a self-contained, single-file publish. This is the canonical
        /// invocation from the packaging standard:
        /// <c>dotnet publish &lt;csproj&gt; -c Release -f &lt;tfm&gt; -r &lt;rid&gt; --self-contained true
        /// -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o &lt;out&gt;</c>.
        /// A version, when supplied, is threaded through <c>-p:Version</c>.
        /// </summary>
        /// <param name="csproj">The project to publish.</param>
        /// <param name="tfm">The target framework.</param>
        /// <param name="rid">The runtime identifier.</param>
        /// <param name="outputDir">The publish output directory.</param>
        /// <param name="version">The version to stamp, or null to leave the project default.</param>
        /// <returns>The ordered argument list for <c>dotnet</c>.</returns>
        public static List<string> BuildPublishArgs(string csproj, string tfm, string rid, string outputDir, string? version)
        {
            return BuildPublishArgs(csproj, tfm, rid, outputDir, version, true, new List<string>());
        }

        /// <summary>
        /// Builds the argument list for a self-contained publish. A single-file publish uses the standard's
        /// invocation; otherwise the executable, the runtime and the native libraries stay separate files, so several
        /// executables published into one folder share them.
        /// </summary>
        /// <param name="csproj">The project to publish.</param>
        /// <param name="tfm">The target framework.</param>
        /// <param name="rid">The runtime identifier.</param>
        /// <param name="outputDir">The publish output directory.</param>
        /// <param name="version">The version to stamp, or null to leave the project default.</param>
        /// <param name="singleFile">Whether to publish a single file.</param>
        /// <param name="properties">Extra MSBuild properties, as <c>Name=Value</c>.</param>
        /// <returns>The ordered argument list for <c>dotnet</c>.</returns>
        public static List<string> BuildPublishArgs(string csproj, string tfm, string rid, string outputDir, string? version, bool singleFile, IReadOnlyList<string> properties)
        {
            if (string.IsNullOrWhiteSpace(csproj)) throw new ArgumentException("csproj is required.", nameof(csproj));
            if (string.IsNullOrWhiteSpace(tfm)) throw new ArgumentException("tfm is required.", nameof(tfm));
            if (string.IsNullOrWhiteSpace(rid)) throw new ArgumentException("rid is required.", nameof(rid));
            if (string.IsNullOrWhiteSpace(outputDir)) throw new ArgumentException("outputDir is required.", nameof(outputDir));

            List<string> args = new List<string>
            {
                "publish",
                csproj,
                "-c", "Release",
                "-f", tfm,
                "-p:TargetFrameworks=" + tfm,
                "-r", rid,
                "--self-contained", "true"
            };

            if (singleFile)
            {
                args.Add("-p:PublishSingleFile=true");
                args.Add("-p:IncludeNativeLibrariesForSelfExtract=true");
            }
            else
            {
                args.Add("-p:PublishSingleFile=false");
            }

            args.Add("-p:DebugType=none");
            args.Add("-p:GenerateDocumentationFile=false");
            foreach (string property in properties ?? new List<string>())
            {
                if (!string.IsNullOrWhiteSpace(property)) args.Add("-p:" + property);
            }

            args.Add("-o");
            args.Add(outputDir);

            if (!string.IsNullOrWhiteSpace(version))
            {
                args.Add("-p:Version=" + version);
            }

            return args;
        }

        /// <summary>
        /// Builds the argument list for a framework-dependent NuGet pack of a .NET tool.
        /// </summary>
        /// <param name="csproj">The tool project to pack.</param>
        /// <param name="outputDir">The directory for the produced <c>.nupkg</c>/<c>.snupkg</c>.</param>
        /// <param name="version">The version to stamp, or null to leave the project default.</param>
        /// <returns>The ordered argument list for <c>dotnet</c>.</returns>
        public static List<string> BuildPackArgs(string csproj, string outputDir, string? version)
        {
            if (string.IsNullOrWhiteSpace(csproj)) throw new ArgumentException("csproj is required.", nameof(csproj));
            if (string.IsNullOrWhiteSpace(outputDir)) throw new ArgumentException("outputDir is required.", nameof(outputDir));

            List<string> args = new List<string>
            {
                "pack",
                csproj,
                "-c", "Release",
                "-o", outputDir
            };

            if (!string.IsNullOrWhiteSpace(version))
            {
                args.Add("-p:Version=" + version);
            }

            return args;
        }

        /// <summary>
        /// Runs a self-contained publish for one artifact/runtime and returns the described output with
        /// its computed SHA-256 checksum. Bundled projects are published into the same folder. A folder that
        /// was already published for the same version and runtime (marked by <see cref="StampPath"/>) is
        /// reused, so the channels of one release run publish each runtime once.
        /// </summary>
        /// <param name="artifact">The artifact to publish.</param>
        /// <param name="tfm">The target framework.</param>
        /// <param name="rid">The runtime identifier.</param>
        /// <param name="repoRoot">Repository root (for resolving the relative csproj path).</param>
        /// <param name="outputDir">The publish output directory.</param>
        /// <param name="version">The version to stamp.</param>
        /// <param name="ct">A cancellation token.</param>
        /// <returns>The published-artifact description.</returns>
        public Task<PublishedArtifact> PublishAsync(
            ArtifactInfo artifact,
            string tfm,
            string rid,
            string repoRoot,
            string outputDir,
            string version,
            CancellationToken ct)
        {
            return PublishAsync(artifact, tfm, rid, repoRoot, outputDir, version, new List<string>(), ct);
        }

        /// <summary>
        /// Runs a self-contained publish for one artifact/runtime with extra MSBuild properties.
        /// </summary>
        /// <param name="artifact">The artifact to publish.</param>
        /// <param name="tfm">The target framework.</param>
        /// <param name="rid">The runtime identifier.</param>
        /// <param name="repoRoot">Repository root (for resolving the relative csproj path).</param>
        /// <param name="outputDir">The publish output directory.</param>
        /// <param name="version">The version to stamp.</param>
        /// <param name="properties">Extra MSBuild properties, as <c>Name=Value</c>.</param>
        /// <param name="ct">A cancellation token.</param>
        /// <returns>The published-artifact description.</returns>
        public async Task<PublishedArtifact> PublishAsync(
            ArtifactInfo artifact,
            string tfm,
            string rid,
            string repoRoot,
            string outputDir,
            string version,
            IReadOnlyList<string> properties,
            CancellationToken ct)
        {
            if (artifact == null) throw new ArgumentNullException(nameof(artifact));

            string stamp = StampPath(outputDir);
            string stampText = version + " " + rid + " " + tfm;
            bool reuse = File.Exists(stamp) && string.Equals(File.ReadAllText(stamp).Trim(), stampText, StringComparison.Ordinal);

            if (!reuse)
            {
                if (Directory.Exists(outputDir)) Directory.Delete(outputDir, true);

                string csproj = Path.Combine(repoRoot, artifact.Csproj.Replace('/', Path.DirectorySeparatorChar));
                await RunPublishAsync(csproj, tfm, rid, repoRoot, outputDir, version, artifact.SingleFile, properties, ct).ConfigureAwait(false);

                // Publish any bundled projects (e.g. the tray agent and the CLI) into the SAME payload directory so
                // one installer ships them side by side.
                foreach (BundledProject bundled in artifact.Bundle)
                {
                    if (string.IsNullOrWhiteSpace(bundled.Csproj)) continue;

                    string bundledCsproj = Path.Combine(repoRoot, bundled.Csproj.Replace('/', Path.DirectorySeparatorChar));
                    await RunPublishAsync(bundledCsproj, tfm, rid, repoRoot, outputDir, version, artifact.SingleFile, properties, ct).ConfigureAwait(false);
                    NormalizeBundledExecutable(outputDir, bundled, rid);
                }

                File.WriteAllText(stamp, stampText + Environment.NewLine);
            }

            string primary = ResolvePrimaryBinary(outputDir, rid, artifact.Csproj);
            PublishedArtifact published = new PublishedArtifact
            {
                ArtifactId = artifact.Id,
                Rid = rid,
                Tfm = tfm,
                PublishDir = outputDir,
                PrimaryBinary = primary,
                Sha256 = File.Exists(primary) ? ComputeSha256(primary) : string.Empty
            };

            foreach (BundledProject bundled in artifact.Bundle)
            {
                if (string.IsNullOrWhiteSpace(bundled.Csproj)) continue;
                published.Bundled.Add(new BundledBinary
                {
                    Role = bundled.Role,
                    FileName = ProjectExecutableName(bundled, rid)
                });
            }

            return published;
        }

        /// <summary>
        /// The file beside a publish folder that records which version, runtime and framework it holds. It is kept
        /// outside the folder so it never ends up in an installer.
        /// </summary>
        /// <param name="publishDir">The publish folder.</param>
        /// <returns>The stamp file's path.</returns>
        public static string StampPath(string publishDir)
        {
            if (publishDir == null) throw new ArgumentNullException(nameof(publishDir));
            return publishDir.TrimEnd('/', '\\') + ".stamp";
        }

        private async Task RunPublishAsync(
            string csproj, string tfm, string rid, string repoRoot, string outputDir, string version, bool singleFile, IReadOnlyList<string> properties, CancellationToken ct)
        {
            List<string> args = BuildPublishArgs(csproj, tfm, rid, outputDir, version, singleFile, properties);
            ProcessResult result = await _runner.RunAsync("dotnet", args, repoRoot, ct).ConfigureAwait(false);
            if (result.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    "dotnet publish of '" + Path.GetFileName(csproj) + "' failed (" + rid + "): exit " + result.ExitCode + Environment.NewLine + result.CombinedOutput);
            }
        }

        /// <summary>
        /// Renames a bundled project's published executable to the command it ships as
        /// (<see cref="ProjectExecutableName"/>). <c>dotnet publish</c> names the app host after the project
        /// (<c>Prima.Tui</c>), but it ships as <c>prima</c>. The app host finds its application by the name it was
        /// built with, so it can be renamed. Does nothing when the file already has the expected name or the
        /// published host is missing.
        /// </summary>
        /// <param name="outputDir">The publish output directory.</param>
        /// <param name="bundled">The bundled project.</param>
        /// <param name="rid">The runtime identifier.</param>
        /// <returns>The executable file name installers should use.</returns>
        public static string NormalizeBundledExecutable(string outputDir, BundledProject bundled, string rid)
        {
            if (bundled == null) throw new ArgumentNullException(nameof(bundled));
            string expected = ProjectExecutableName(bundled, rid);
            bool isWindows = ChannelHelpers.OsForRid(rid) == TargetOs.Windows;
            string published = Path.GetFileNameWithoutExtension(bundled.Csproj) + (isWindows ? ".exe" : string.Empty);
            string from = Path.Combine(outputDir, published);
            string to = Path.Combine(outputDir, expected);
            if (!string.Equals(published, expected, StringComparison.Ordinal) && File.Exists(from))
            {
                File.Move(from, to, true);
            }

            return expected;
        }

        /// <summary>
        /// The executable file name installers use for a bundled project: its <see cref="BundledProject.Command"/>
        /// when set, otherwise the project name. Windows adds <c>.exe</c>.
        /// </summary>
        /// <param name="bundled">The bundled project.</param>
        /// <param name="rid">The runtime identifier.</param>
        /// <returns>The expected executable file name (no directory).</returns>
        public static string ProjectExecutableName(BundledProject bundled, string rid)
        {
            if (bundled == null) throw new ArgumentNullException(nameof(bundled));
            string stem = string.IsNullOrWhiteSpace(bundled.Command) ? Path.GetFileNameWithoutExtension(bundled.Csproj) : bundled.Command;
            bool isWindows = ChannelHelpers.OsForRid(rid) == TargetOs.Windows;
            return isWindows ? stem + ".exe" : stem;
        }

        /// <summary>
        /// Resolves the primary launcher inside a publish directory: the app host named after the primary project.
        /// </summary>
        /// <param name="publishDir">The publish output directory.</param>
        /// <param name="rid">The runtime identifier.</param>
        /// <param name="csproj">The primary project.</param>
        /// <returns>The path to the primary binary.</returns>
        public static string ResolvePrimaryBinary(string publishDir, string rid, string csproj)
        {
            bool isWindows = ChannelHelpers.OsForRid(rid) == TargetOs.Windows;
            string name = Path.GetFileNameWithoutExtension(csproj) + (isWindows ? ".exe" : string.Empty);
            return Path.Combine(publishDir, name);
        }

        /// <summary>
        /// Computes the lowercase-hex SHA-256 of a file.
        /// </summary>
        /// <param name="path">The file to hash.</param>
        /// <returns>The lowercase-hex digest.</returns>
        public static string ComputeSha256(string path)
        {
            using (FileStream stream = File.OpenRead(path))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(stream);
                return ToHex(hash);
            }
        }

        /// <summary>
        /// Computes the lowercase-hex SHA-256 of a byte buffer.
        /// </summary>
        /// <param name="bytes">The bytes to hash.</param>
        /// <returns>The lowercase-hex digest.</returns>
        public static string ComputeSha256(byte[] bytes)
        {
            using (SHA256 sha = SHA256.Create())
            {
                return ToHex(sha.ComputeHash(bytes));
            }
        }

        private static string ToHex(byte[] bytes)
        {
            System.Text.StringBuilder builder = new System.Text.StringBuilder(bytes.Length * 2);
            foreach (byte b in bytes)
            {
                builder.Append(b.ToString("x2"));
            }

            return builder.ToString();
        }
    }
}
