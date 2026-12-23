namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Reflection;
    using System.Text;
    using System.Text.RegularExpressions;
    using Prima.Publisher.Channels;
    using Prima.Publisher.Channels.Drivers;
    using Prima.Publisher.Manifest;
    using Prima.Publisher.Publishing;
    using Touchstone.Core;

    /// <summary>
    /// Prima.Publisher, which builds the installers from publisher.json. The cases read the repository's own
    /// publisher.json, so they check what a release actually ships: every installer carries the desktop app and
    /// the four commands from one shared folder, puts the commands on PATH, and targets the right CPU.
    /// </summary>
    public static class PrimaPublisherSuites
    {
        private const string _SuiteId = "Publisher";
        private const string _Version = "0.1.0";
        private static readonly string[] _Commands = new string[] { "prima", "Prima.Training", "Prima.FineTuning", "Prima.Inference" };

        /// <summary>
        /// Creates the suite.
        /// </summary>
        /// <returns>The suite.</returns>
        public static TestSuiteDescriptor PublisherSuite()
        {
            return new TestSuiteDescriptor(
                suiteId: _SuiteId,
                displayName: "Installers",
                cases: new List<TestCaseDescriptor>
                {
                    TuiCase.Plain(_SuiteId, "ManifestIsValid", "publisher.json parses and validates", () =>
                    {
                        PublisherManifest manifest = Manifest();
                        ManifestValidator.Validate(manifest);
                        TestAssertion.Equal("prima", manifest.Project.Name, "The project name is wrong.");
                        TestAssertion.Equal("ai.latticetech.prima", manifest.Project.Identifier, "The identifier is wrong.");
                        TestAssertion.Equal("Lattice AI, LLC", manifest.Project.Publisher, "The publisher is wrong.");
                    }),

                    TuiCase.Plain(_SuiteId, "NoVersionInManifest", "A version written into publisher.json fails validation", () =>
                    {
                        PublisherManifest manifest = Manifest();
                        manifest.Version = "9.9.9";
                        TestAssertion.True(ManifestValidator.Collect(manifest).Any(error => error.Contains("version", StringComparison.OrdinalIgnoreCase)), "The version error is missing.");
                        TestAssertion.Throws<ManifestValidationException>(() => ManifestValidator.Validate(manifest), "Validation should fail.");
                    }),

                    TuiCase.Plain(_SuiteId, "OnePayload", "The desktop artifact bundles the terminal app and the three tools into one shared folder", () =>
                    {
                        ArtifactInfo artifact = Manifest().GetArtifact("desktop");
                        TestAssertion.False(artifact.SingleFile, "The payload should be a shared folder, not single-file executables.");
                        TestAssertion.Equal("prima", artifact.ArchiveName, "The archive name is wrong.");
                        List<string> names = artifact.Bundle.Select(bundled => PublishService.ProjectExecutableName(bundled, "linux-x64")).ToList();
                        foreach (string command in _Commands)
                        {
                            TestAssertion.Contains(command, names, command + " is not bundled.");
                        }

                        TestAssertion.True(artifact.Bundle.All(bundled => bundled.Role == "cli"), "Every bundled project should be a command.");
                        TestAssertion.Equal("prima.exe", PublishService.ProjectExecutableName(artifact.Bundle[0], "win-arm64"), "Windows commands end in .exe.");
                    }),

                    TuiCase.Plain(_SuiteId, "Runtimes", "Five runtimes, no Intel Mac, and CPU libtorch on x64", () =>
                    {
                        PublisherManifest manifest = Manifest();
                        foreach (string rid in new string[] { "win-x64", "win-arm64", "osx-arm64", "linux-x64", "linux-arm64" })
                        {
                            TestAssertion.Contains(rid, manifest.Build.Runtimes, rid + " is missing.");
                        }

                        TestAssertion.False(manifest.Build.Runtimes.Contains("osx-x64"), "There is no libtorch for Intel Macs.");
                        TestAssertion.Contains("PrimaTorchBackend=cpu-win-x64", manifest.Build.PropertiesFor("win-x64"), "Windows x64 should use CPU libtorch.");
                        TestAssertion.Contains("PrimaTorchBackend=cpu-linux-x64", manifest.Build.PropertiesFor("linux-x64"), "Linux x64 should use CPU libtorch.");
                        TestAssertion.Equal(0, manifest.Build.PropertiesFor("osx-arm64").Count, "macOS needs no extra properties.");
                    }),

                    TuiCase.Plain(_SuiteId, "ChannelsPerSystem", "Each system builds its own installers, and package managers stay off", () =>
                    {
                        PublisherManifest manifest = Manifest();
                        TestAssertion.Equal("inno", string.Join(" ", ChannelPlacement.ChannelsFor(manifest, "windows")), "The Windows channels are wrong.");
                        TestAssertion.Equal("dmg pkg", string.Join(" ", ChannelPlacement.ChannelsFor(manifest, "macos").OrderBy(name => name, StringComparer.Ordinal)), "The macOS channels are wrong.");
                        TestAssertion.Equal("appimage debrpm", string.Join(" ", ChannelPlacement.ChannelsFor(manifest, "linux").OrderBy(name => name, StringComparer.Ordinal)), "The Linux channels are wrong.");
                        foreach (KeyValuePair<string, ChannelConfig> channel in manifest.Channels.Where(channel => ChannelPlacement.IsPackageManager(channel.Key, channel.Value)))
                        {
                            TestAssertion.False(channel.Value.Enabled, channel.Key + " should be disabled.");
                        }

                        TestAssertion.False(manifest.Channels.ContainsKey("nuget") && manifest.Channels["nuget"].Enabled, "Nothing is published to NuGet.");
                    }),

                    TuiCase.Plain(_SuiteId, "PublishArguments", "The shared folder publishes self-contained, not single-file, with the runtime's properties", () =>
                    {
                        string joined = string.Join(" ", PublishService.BuildPublishArgs("src/Prima.Desktop/Prima.Desktop.csproj", "net10.0", "win-x64", "out", _Version, false, new List<string> { "PrimaTorchBackend=cpu-win-x64" }));
                        TestAssertion.True(joined.Contains("--self-contained true", StringComparison.Ordinal), "The publish should be self-contained.");
                        TestAssertion.True(joined.Contains("-p:PublishSingleFile=false", StringComparison.Ordinal), "The publish should not be single-file.");
                        TestAssertion.False(joined.Contains("IncludeNativeLibrariesForSelfExtract", StringComparison.Ordinal), "A folder publish has nothing to self-extract.");
                        TestAssertion.True(joined.Contains("-p:PrimaTorchBackend=cpu-win-x64", StringComparison.Ordinal), "The runtime's property is missing.");
                        TestAssertion.True(joined.Contains("-p:DebugType=none", StringComparison.Ordinal), "Symbols should be left out.");
                        TestAssertion.True(joined.Contains("-p:Version=" + _Version, StringComparison.Ordinal), "The version should be stamped.");
                        string single = string.Join(" ", PublishService.BuildPublishArgs("a.csproj", "net10.0", "linux-x64", "out", _Version));
                        TestAssertion.True(single.Contains("-p:PublishSingleFile=true", StringComparison.Ordinal), "The single-file form changed.");
                    }),

                    TuiCase.Plain(_SuiteId, "StampOutsideFolder", "The publish cache's stamp sits beside the folder, so it never ships", () =>
                    {
                        string folder = Path.Combine("staging", "publish", "desktop", "osx-arm64");
                        TestAssertion.Equal(folder + ".stamp", PublishService.StampPath(folder + Path.DirectorySeparatorChar), "The stamp path is wrong.");
                        TestAssertion.Equal(Path.GetDirectoryName(folder), Path.GetDirectoryName(PublishService.StampPath(folder)), "The stamp should be beside the folder.");
                    }),

                    TuiCase.Plain(_SuiteId, "FileNames", "Installer file names follow the standard", () =>
                    {
                        ArtifactInfo artifact = Manifest().GetArtifact("desktop");
                        TestAssertion.Equal("prima-0.1.0-linux-x64.tar.gz", Naming.ArtifactArchive("prima", artifact, _Version, "linux-x64"), "The archive name is wrong.");
                        TestAssertion.Equal("prima-0.1.0-win-arm64.zip", Naming.ArtifactArchive("prima", artifact, _Version, "win-arm64"), "The Windows archive name is wrong.");
                        TestAssertion.Equal("prima-0.1.0-win-x64-setup.exe", Naming.InnoInstaller("prima", _Version, "win-x64"), "The installer name is wrong.");
                        TestAssertion.Equal("prima-0.1.0-osx-arm64.pkg", Naming.Pkg("prima", _Version, "osx-arm64"), "The .pkg name is wrong.");
                        TestAssertion.Equal("prima_0.1.0_arm64.deb", Naming.Deb("prima", _Version, "linux-arm64"), "The .deb name is wrong.");
                        TestAssertion.Equal("prima-0.1.0-1.x86_64.rpm", Naming.Rpm("prima", _Version, "linux-x64"), "The .rpm name is wrong.");
                        TestAssertion.Equal("Prima-0.1.0-aarch64.AppImage", Naming.AppImage("Prima", _Version, "linux-arm64"), "The AppImage name is wrong.");
                    }),

                    TuiCase.Plain(_SuiteId, "WindowsInstaller", "The Windows installer targets its CPU, shows the license, and puts the commands on PATH and takes them off on uninstall", () =>
                    {
                        string x64 = Find(Plan(new InnoSetupDriver(), "inno", "win-x64"), "win-x64.iss");
                        string arm64 = Find(Plan(new InnoSetupDriver(), "inno", "win-arm64"), "win-arm64.iss");
                        TestAssertion.True(x64.Contains("ArchitecturesAllowed=x64compatible", StringComparison.Ordinal), "The x64 installer should allow x64.");
                        TestAssertion.True(arm64.Contains("ArchitecturesAllowed=arm64", StringComparison.Ordinal), "The ARM64 installer should allow only ARM64.");
                        TestAssertion.True(x64.Contains("AppVersion=" + _Version, StringComparison.Ordinal), "The version is missing.");
                        TestAssertion.True(x64.Contains("LicenseFile=", StringComparison.Ordinal), "The license page is missing.");
                        TestAssertion.True(x64.Contains("NeedsAddPath", StringComparison.Ordinal), "The commands are not put on PATH.");
                        TestAssertion.True(x64.Contains("NeedsAddPath(Param: string)", StringComparison.Ordinal) && x64.Contains("ExpandConstant(Param)", StringComparison.Ordinal), "A reinstall would add the folder to PATH again.");
                        TestAssertion.True(x64.Contains("CurUninstallStepChanged", StringComparison.Ordinal) && x64.Contains("usPostUninstall", StringComparison.Ordinal), "Uninstalling does not take the folder off PATH.");
                        TestAssertion.True(x64.IndexOf("function RemovePathEntry", StringComparison.Ordinal) < x64.IndexOf("function NeedsAddPath", StringComparison.Ordinal), "Pascal needs RemovePathEntry declared before NeedsAddPath uses it.");
                        TestAssertion.True(x64.Contains("AppPublisher=Lattice AI, LLC", StringComparison.Ordinal), "The publisher is missing.");
                        TestAssertion.True(x64.Contains("Name: \"gpusupport\"", StringComparison.Ordinal), "The x64 installer does not offer GPU support.");
                        TestAssertion.True(x64.Contains("Check: FileExistsExpanded('{sys}\\nvidia-smi.exe')", StringComparison.Ordinal) && x64.Contains("function FileExistsExpanded", StringComparison.Ordinal), "GPU support should be offered only with an NVIDIA driver.");
                        TestAssertion.True(x64.Contains("Parameters: \"gpu install --pause-on-error\"; StatusMsg:", StringComparison.Ordinal) && x64.Contains("Tasks: gpusupport; Flags: runasoriginaluser waituntilterminated", StringComparison.Ordinal), "GPU support must download as the signed-in user, who it is installed for.");
                        TestAssertion.True(x64.Contains("Parameters: \"gpu remove\"; Flags: runhidden; RunOnceId: \"Undogpusupport\"", StringComparison.Ordinal), "Uninstalling leaves GPU support on the disk.");
                        TestAssertion.True(x64.IndexOf("[Run]", StringComparison.Ordinal) < x64.IndexOf("gpu install", StringComparison.Ordinal) && x64.IndexOf("gpu install", StringComparison.Ordinal) < x64.IndexOf("postinstall", StringComparison.Ordinal), "GPU support should download before the app is launched.");
                        TestAssertion.Equal(1, Regex.Matches(x64, "^\\[Code\\]", RegexOptions.Multiline).Count, "The script needs exactly one [Code] section.");
                        TestAssertion.False(arm64.Contains("gpusupport", StringComparison.Ordinal), "There is no CUDA libtorch for Windows on ARM.");
                        TestAssertion.True(x64.Contains("icon.ico", StringComparison.Ordinal), "The installer icon is missing.");
                        TestAssertion.True(x64.Contains("AppId={{" + StableGuid.FromString("inno:ai.latticetech.prima") + "}", StringComparison.Ordinal), "The AppId must stay the same so upgrades replace the old version.");
                        foreach (string command in _Commands)
                        {
                            TestAssertion.True(x64.Contains(command, StringComparison.Ordinal), "The welcome page does not mention " + command + ".");
                        }
                    }),

                    TuiCase.Plain(_SuiteId, "OptionalStepChecks", "An optional installer step must have a usable name, text and program", () =>
                    {
                        ChannelConfig config = Manifest().Channels["inno"];
                        TestAssertion.Equal(1, InnoOptionalStep.For(config, "win-x64").Count, "win-x64 should have the GPU step.");
                        TestAssertion.Equal(0, InnoOptionalStep.For(config, "win-arm64").Count, "win-arm64 should have no GPU step.");
                        ChannelConfig bad = new ChannelConfig();
                        bad.Options["optionalSteps"] = System.Text.Json.JsonDocument.Parse("[{ \"name\": \"gpu support\", \"description\": \"x\", \"file\": \"prima.exe\" }]").RootElement.Clone();
                        TestAssertion.Throws<ManifestValidationException>(() => InnoOptionalStep.For(bad, "win-x64"), "A name with a space was accepted.");
                        bad.Options["optionalSteps"] = System.Text.Json.JsonDocument.Parse("[{ \"name\": \"gpu\", \"description\": \"x\" }]").RootElement.Clone();
                        TestAssertion.Throws<ManifestValidationException>(() => InnoOptionalStep.For(bad, "win-x64"), "A step without a program was accepted.");
                        TestAssertion.Equal(0, InnoOptionalStep.For(new ChannelConfig(), "win-x64").Count, "No option should mean no steps.");
                    }),

                    TuiCase.Plain(_SuiteId, "MacPackage", "The .pkg links every command into /usr/local/bin and signs the app ad hoc", () =>
                    {
                        ChannelPlan plan = Plan(new PkgDriver(), "pkg", "osx-arm64");
                        string postinstall = Find(plan, "postinstall");
                        foreach (string command in _Commands)
                        {
                            TestAssertion.True(postinstall.Contains("/usr/local/bin/" + command, StringComparison.Ordinal), "The .pkg does not link " + command + ".");
                        }

                        TestAssertion.True(plan.Commands.Any(command => command.Executable == "codesign" && command.Arguments.Contains("-")), "The app should be ad-hoc signed.");
                        TestAssertion.True(Find(plan, "Info.plist").Contains("ai.latticetech.prima", StringComparison.Ordinal), "The bundle identifier is missing.");
                    }),

                    TuiCase.Plain(_SuiteId, "MacBundleStaysFlat", "A shared-folder app keeps its files beside the executable, where .NET looks for them", () =>
                    {
                        ChannelPlan folder = Plan(new DmgDriver(), "dmg", "osx-arm64");
                        TestAssertion.False(folder.Files.Any(file => file.RelativePath.Contains("move-non-code", StringComparison.Ordinal)), "Moving the assemblies out of Contents/MacOS breaks the commands.");
                        ChannelPlan single = Plan(new DmgDriver(), "dmg", "osx-arm64", true);
                        TestAssertion.True(single.Files.Any(file => file.RelativePath.Contains("move-non-code", StringComparison.Ordinal)), "A single-file app still moves non-code files.");
                    }),

                    TuiCase.Plain(_SuiteId, "LinuxPackages", "The .deb and .rpm link every command into /usr/bin and add a menu entry", () =>
                    {
                        ChannelPlan plan = Plan(new DebRpmDriver(), "debrpm", "linux-x64");
                        foreach (string command in _Commands)
                        {
                            TestAssertion.True(plan.Commands.Any(shell => shell.Executable == "ln" && shell.Arguments.Any(argument => argument.EndsWith("/usr/bin/" + command, StringComparison.Ordinal))), "The packages do not link " + command + ".");
                        }

                        TestAssertion.True(Find(plan, ".desktop").Contains("Exec=/opt/prima/Prima.Desktop", StringComparison.Ordinal), "The menu entry should open the desktop app.");
                        TestAssertion.True(plan.Commands.Any(shell => shell.Executable == "fpm" && shell.Arguments.Contains("amd64")), "The .deb should be amd64.");
                    })
                });
        }

        private static PublisherManifest Manifest()
        {
            Assembly assembly = typeof(PrimaPublisherSuites).Assembly;
            using Stream stream = assembly.GetManifestResourceStream("publisher.json") ?? throw new InvalidOperationException("publisher.json is not embedded.");
            using StreamReader reader = new StreamReader(stream, Encoding.UTF8);
            return PublisherManifest.Parse(reader.ReadToEnd());
        }

        private static ChannelPlan Plan(IChannelDriver driver, string channel, string rid, bool singleFile = false)
        {
            PublisherManifest manifest = Manifest();
            ArtifactInfo artifact = manifest.GetArtifact("desktop");
            artifact.SingleFile = singleFile;
            ChannelConfig config = manifest.Channels[channel];
            string root = Path.Combine(Path.GetTempPath(), "prima-publisher-test");
            string publishDir = Path.Combine(root, "publish", rid);
            PublishedArtifact published = new PublishedArtifact
            {
                ArtifactId = artifact.Id,
                Rid = rid,
                Tfm = "net10.0",
                PublishDir = publishDir,
                PrimaryBinary = Path.Combine(publishDir, PublishService.ProjectExecutableName(new BundledProject { Csproj = artifact.Csproj }, rid)),
                Sha256 = "00",
                ArchivePath = Path.Combine(root, "out", Naming.ArtifactArchive("prima", artifact, _Version, rid)),
                ArchiveSha256 = "00"
            };
            foreach (BundledProject bundled in artifact.Bundle)
            {
                published.Bundled.Add(new BundledBinary { Role = bundled.Role, FileName = PublishService.ProjectExecutableName(bundled, rid) });
            }

            PublisherContext context = new PublisherContext(manifest, _Version, root, Path.Combine(root, "staging"), Path.Combine(root, "out"), artifact,
                new List<PublishedArtifact> { published }, fileName => "https://github.com/jchristn/Prima/releases/download/v" + _Version + "/" + fileName);
            ChannelConfig only = new ChannelConfig { Enabled = true, Artifact = config.Artifact, Driver = config.Driver, Runtimes = new List<string> { rid }, Options = config.Options };
            return driver.Plan(context, only);
        }

        private static string Find(ChannelPlan plan, string pathEnd)
        {
            GeneratedFile? file = plan.Files.FirstOrDefault(candidate => candidate.RelativePath.EndsWith(pathEnd, StringComparison.Ordinal));
            return TestAssertion.NotNull(file, "The " + plan.Channel + " plan has no file ending in " + pathEnd + ".").Content;
        }
    }
}
