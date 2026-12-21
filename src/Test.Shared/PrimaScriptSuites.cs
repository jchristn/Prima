namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Reflection;
    using System.Text;
    using Touchstone.Core;

    /// <summary>
    /// The scripts that install, reinstall and remove the terminal app.
    /// </summary>
    public static class PrimaScriptSuites
    {
        private const string _SuiteId = "Scripts";
        private const string _Prefix = "scripts/";

        /// <summary>
        /// Creates the suite.
        /// </summary>
        /// <returns>The suite.</returns>
        public static TestSuiteDescriptor ScriptSuite()
        {
            return new TestSuiteDescriptor(
                suiteId: _SuiteId,
                displayName: "Install Scripts",
                cases: new List<TestCaseDescriptor>
                {
                    TuiCase.Plain(_SuiteId, "EveryFolderIsComplete", "Every operating system has a script to install, reinstall and remove", () =>
                    {
                        IReadOnlyDictionary<string, string> scripts = Load();
                        foreach (string system in new string[] { "linux", "wsl", "wsl2", "macos", "windows" })
                        {
                            foreach (string action in new string[] { "install", "reinstall", "remove" })
                            {
                                string name = system + "/" + action + "-tool" + (system == "windows" ? ".bat" : ".sh");
                                TestAssertion.True(scripts.ContainsKey(name), name + " is missing.");
                                string caller = system == "windows" ? "_tool.bat\" " + action : action;
                                TestAssertion.True(scripts[name].Contains(caller, StringComparison.Ordinal), name + " should " + action + ".");
                            }
                        }
                    }),

                    TuiCase.Plain(_SuiteId, "SameOptions", "The shell and Windows scripts know the same options and package", () =>
                    {
                        IReadOnlyDictionary<string, string> scripts = Load();
                        foreach (string expected in new string[] { "--framework", "--cpu", "--cuda", "--help", "Prima.Tui", "PrimaTorchBackend" })
                        {
                            TestAssertion.True(scripts["common/tool.sh"].Contains(expected, StringComparison.Ordinal), "The shell script lacks " + expected);
                            TestAssertion.True(scripts["windows/_tool.bat"].Contains(expected, StringComparison.Ordinal), "The Windows script lacks " + expected);
                        }
                    }),

                    TuiCase.Plain(_SuiteId, "LineEndings", "Shell scripts use LF and batch files use CRLF", () =>
                    {
                        foreach (KeyValuePair<string, string> script in Load())
                        {
                            int lines = script.Value.Count(character => character == '\n');
                            int returns = script.Value.Count(character => character == '\r');
                            TestAssertion.Equal(script.Key.EndsWith(".bat", StringComparison.Ordinal) ? lines : 0, returns, script.Key + " has the wrong line endings.");
                        }
                    }),

                    TuiCase.Plain(_SuiteId, "BatchLabels", "Every jump in the Windows script has a target", () =>
                    {
                        string[] lines = Load()["windows/_tool.bat"].Split("\r\n");
                        HashSet<string> labels = lines.Where(line => line.StartsWith(':')).Select(line => line.Substring(1).Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
                        foreach (string line in lines.Where(line => !line.StartsWith("rem ", StringComparison.OrdinalIgnoreCase)))
                        {
                            string[] words = line.Split(new char[] { ' ', '(', ')' }, StringSplitOptions.RemoveEmptyEntries);
                            for (int i = 0; i < words.Length - 1; i++)
                            {
                                if (string.Equals(words[i], "goto", StringComparison.OrdinalIgnoreCase))
                                {
                                    TestAssertion.True(labels.Contains(words[i + 1].TrimStart(':')), "No label for: " + line);
                                }
                            }
                        }
                    }),

                    TuiCase.Folder(_SuiteId, "ShellSyntax", "The shell accepts every shell script", (folder, token) =>
                    {
                        if (OperatingSystem.IsWindows())
                        {
                            return;
                        }

                        foreach (KeyValuePair<string, string> script in Load().Where(script => script.Key.EndsWith(".sh", StringComparison.Ordinal)))
                        {
                            string path = Path.Combine(folder, script.Key.Replace('/', '-'));
                            File.WriteAllText(path, script.Value);
                            string problems = CheckSyntax(path);
                            TestAssertion.True(problems.Length == 0, script.Key + ": " + problems);
                        }
                    })
                });
        }

        private static string CheckSyntax(string path)
        {
            ProcessStartInfo start = new ProcessStartInfo("bash")
            {
                RedirectStandardError = true,
                UseShellExecute = false
            };
            start.ArgumentList.Add("-n");
            start.ArgumentList.Add(path);
            try
            {
                using Process process = Process.Start(start)!;
                string problems = process.StandardError.ReadToEnd();
                process.WaitForExit();
                return process.ExitCode == 0 ? string.Empty : problems;
            }
            catch (Win32Exception)
            {
                // Without bash there is nothing to check with.
                return string.Empty;
            }
        }

        private static IReadOnlyDictionary<string, string> Load()
        {
            Assembly assembly = typeof(PrimaScriptSuites).Assembly;
            Dictionary<string, string> scripts = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string resource in assembly.GetManifestResourceNames())
            {
                string name = resource.Replace('\\', '/');
                if (name.StartsWith(_Prefix, StringComparison.Ordinal))
                {
                    using StreamReader reader = new StreamReader(assembly.GetManifestResourceStream(resource)!, Encoding.UTF8);
                    scripts[name.Substring(_Prefix.Length)] = reader.ReadToEnd();
                }
            }

            return scripts;
        }
    }
}
