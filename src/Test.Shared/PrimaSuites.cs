namespace Test.Shared
{
    using System.Collections.Generic;

    using Touchstone.Core;

    /// <summary>
    /// Central source of truth for all Prima Touchstone test suites.
    /// </summary>
    public static class PrimaSuites
    {
        private const int MaximumCaseNameLength = 20;
        private static readonly Dictionary<string, string> SuiteDisplayNames = new Dictionary<string, string>
        {
            { "Device", "Dev" },
            { "Tokenizer", "Tok" },
            { "Core.Data", "Data" },
            { "Safety", "Safe" },
            { "Governor", "Gov" },
            { "Training", "Train" },
            { "Export", "Export" },
            { "Desktop.BackgroundTask", "BgTask" },
            { "Desktop.ModelRepository", "ModelRepo" },
            { "Desktop.ConversionJobRepository", "ConvJob" },
            { "Desktop.SettingsRepository", "Settings" },
            { "Desktop.Converters", "Convert" },
            { "Desktop.DatasetRepository", "Dataset" },
            { "Desktop.TrainingRunRepository", "Runs" },
            { "Desktop.ThermalEventRepository", "Thermal" },
            { "Desktop.Migrations", "Migrate" },
            { "Desktop.Infrastructure", "Infra" },
            { "Scripts", "Scripts" },
            { "Memory", "Memory" },
            { "Workbench", "Bench" },
            { "Tui.Text", "TuiText" },
            { "Tui.Shell", "TuiShell" },
            { "Tui.Screens", "TuiScreen" },
            { "Tui.Flows", "TuiFlow" },
            { "Core.Sampling", "Sample" },
            { "Core.Vocabulary", "Vocab" },
            { "Core.DataDiscovery", "Discover" }
        };

        private static readonly Dictionary<string, string> TokenDisplayNames = new Dictionary<string, string>
        {
            { "And", "" },
            { "Are", "" },
            { "Async", "" },
            { "Back", "Back" },
            { "Batches", "Batch" },
            { "Blocks", "Block" },
            { "Build", "Build" },
            { "Byte", "Byte" },
            { "Cancel", "Cancel" },
            { "Cancels", "Cancel" },
            { "Character", "Char" },
            { "Chart", "Chart" },
            { "Coalesces", "Coalesce" },
            { "Complete", "Complete" },
            { "Completes", "Complete" },
            { "Configuration", "Config" },
            { "Continues", "Continue" },
            { "Controller", "Ctrl" },
            { "Conversion", "Conv" },
            { "Converter", "Convert" },
            { "Cpu", "CPU" },
            { "Data", "" },
            { "Dataset", "Data" },
            { "Database", "Db" },
            { "Default", "Default" },
            { "Defaults", "Defaults" },
            { "Directory", "Dir" },
            { "Disabled", "Disabled" },
            { "Downsamples", "Downsample" },
            { "Duplicate", "Dup" },
            { "Empty", "Empty" },
            { "Endpoint", "End" },
            { "Endpoints", "Ends" },
            { "Events", "Events" },
            { "Execute", "Exec" },
            { "Factory", "Factory" },
            { "Files", "Files" },
            { "Fine", "Fine" },
            { "Format", "Format" },
            { "Forward", "Forward" },
            { "Generate", "Gen" },
            { "Helper", "" },
            { "Handles", "Handles" },
            { "Hasher", "Hash" },
            { "Hashes", "Hash" },
            { "Inference", "Infer" },
            { "Invalid", "Bad" },
            { "Inputs", "Inputs" },
            { "Json", "Json" },
            { "Jsonl", "Jsonl" },
            { "Keyboard", "Key" },
            { "Limits", "Limits" },
            { "Load", "Load" },
            { "Loader", "" },
            { "Loading", "Load" },
            { "Manager", "Mgr" },
            { "Maximum", "Max" },
            { "Metadata", "Meta" },
            { "Migrates", "Migrate" },
            { "Missing", "Miss" },
            { "Model", "Model" },
            { "Models", "Models" },
            { "Mutations", "Mutations" },
            { "Notification", "Notify" },
            { "Optimize", "Optimize" },
            { "Optimizer", "Opt" },
            { "Orders", "Order" },
            { "Original", "Orig" },
            { "Parameter", "Param" },
            { "Parameters", "Params" },
            { "Plain", "Plain" },
            { "Progress", "Progress" },
            { "Protection", "Protection" },
            { "Publishes", "Publish" },
            { "Quantization", "Quant" },
            { "Recent", "Recent" },
            { "Records", "Records" },
            { "Rejects", "Reject" },
            { "Repeated", "Repeat" },
            { "Reports", "Report" },
            { "Repository", "Repo" },
            { "Reset", "Reset" },
            { "Restore", "Restore" },
            { "Returns", "Returns" },
            { "Round", "Round" },
            { "Serializer", "Serializer" },
            { "Service", "Svc" },
            { "Settings", "Settings" },
            { "Statistics", "Stats" },
            { "Structured", "Struct" },
            { "Successfully", "OK" },
            { "Suppresses", "Suppress" },
            { "Synthetic", "Synth" },
            { "Temperature", "Temp" },
            { "Thermal", "Therm" },
            { "Throttle", "Throttle" },
            { "Tokenizer", "Tok" },
            { "Training", "Train" },
            { "Throws", "Throw" },
            { "Until", "Until" },
            { "Validation", "Valid" },
            { "Vocabulary", "Vocab" },
            { "Window", "Window" },
            { "Without", "Without" },
        };

        /// <summary>
        /// Gets every shared suite used by all test runners.
        /// </summary>
        public static IReadOnlyList<TestSuiteDescriptor> All
        {
            get
            {
                return NormalizeDisplayNames(
                    new List<TestSuiteDescriptor>
                    {
                        PrimaCoreSuites.DeviceSuite(),
                        PrimaDeviceSelectionSuites.DeviceSelectionSuite(),
                        PrimaCoreSuites.TokenizerSuite(),
                        PrimaCoreDataSuites.DataSuite(),
                        PrimaGenerationSuites.SamplingSuite(),
                        PrimaGenerationSuites.VocabularySuite(),
                        PrimaGenerationSuites.DataDiscoverySuite(),
                        PrimaSafetySuites.SafetySuite(),
                        PrimaGovernorSuites.GovernorSuite(),
                        PrimaResumeSuites.ResumeSuite(),
                        PrimaSettingsSuites.SettingsSuite(),
                        PrimaTrainingSuites.TrainingWorkflowSuite(),
                        PrimaScriptSuites.ScriptSuite(),
                        PrimaPublisherSuites.PublisherSuite(),
                        PrimaGpuSupportSuites.GpuSupportSuite(),
                        PrimaMemorySuites.MemorySuite(),
                        PrimaExportSuites.ExportSuite(),
                        PrimaDesktopSuites.BackgroundTaskSuite(),
                        PrimaDesktopSuites.ModelRepositorySuite(),
                        PrimaDesktopSuites.ConversionJobRepositorySuite(),
                        PrimaDesktopSuites.SettingsRepositorySuite(),
                        PrimaDesktopSuites.ConverterSuite(),
                        PrimaDesktopSafetySuites.DesktopSafetySuite(),
                        PrimaDesktopRepositorySuites.DatasetRepositorySuite(),
                        PrimaDesktopRepositorySuites.TrainingRunRepositorySuite(),
                        PrimaDesktopRepositorySuites.ThermalEventRepositorySuite(),
                        PrimaDesktopRepositorySuites.MigrationSuite(),
                        PrimaDesktopInfrastructureSuites.InfrastructureSuite(),
                        PrimaWorkbenchSuites.WorkbenchSuite(),
                        PrimaTuiSuites.TextSuite(),
                        PrimaTuiSuites.ShellSuite(),
                        PrimaTuiScreenSuites.ScreenSuite(),
                        PrimaTuiScreenSuites.FlowSuite()
                    });
            }
        }

        private static IReadOnlyList<TestSuiteDescriptor> NormalizeDisplayNames(IReadOnlyList<TestSuiteDescriptor> suites)
        {
            List<TestSuiteDescriptor> normalizedSuites = new List<TestSuiteDescriptor>(suites.Count);

            foreach (TestSuiteDescriptor suite in suites)
            {
                List<TestCaseDescriptor> normalizedCases = new List<TestCaseDescriptor>(suite.Cases.Count);

                foreach (TestCaseDescriptor testCase in suite.Cases)
                {
                    int caseNumber = normalizedCases.Count + 1;

                    normalizedCases.Add(
                        new TestCaseDescriptor(
                            suiteId: testCase.SuiteId,
                            caseId: testCase.CaseId,
                            displayName: CreateDisplayName(testCase.SuiteId, testCase.CaseId, caseNumber),
                            executeAsync: testCase.ExecuteAsync,
                            tags: testCase.Tags,
                            skip: testCase.Skip,
                            skipReason: testCase.SkipReason));
                }

                normalizedSuites.Add(
                    new TestSuiteDescriptor(
                        suiteId: suite.SuiteId,
                        displayName: suite.SuiteId,
                        cases: normalizedCases,
                        beforeSuiteAsync: suite.BeforeSuiteAsync,
                        afterSuiteAsync: suite.AfterSuiteAsync));
            }

            return normalizedSuites;
        }

        private static string CreateDisplayName(string suiteId, string caseId, int caseNumber)
        {
            return ShortenSuiteId(suiteId) + "." + caseNumber.ToString("00") + "." + ShortenCaseId(caseId);
        }

        private static string ShortenSuiteId(string suiteId)
        {
            if (SuiteDisplayNames.TryGetValue(suiteId, out string? displayName))
            {
                return displayName;
            }

            return suiteId.Replace(".", string.Empty);
        }

        private static string ShortenCaseId(string caseId)
        {
            List<string> tokens = SplitIdentifier(caseId);
            string shortened = AbbreviateTokens(tokens);

            if (shortened.Length <= MaximumCaseNameLength)
            {
                return shortened;
            }

            return shortened.Substring(0, MaximumCaseNameLength);
        }

        private static string AbbreviateTokens(List<string> tokens)
        {
            string shortened = string.Empty;

            foreach (string token in tokens)
            {
                string part = token;
                if (TokenDisplayNames.TryGetValue(token, out string? replacement))
                {
                    part = replacement;
                }

                shortened += part;
            }

            return shortened;
        }

        private static List<string> SplitIdentifier(string identifier)
        {
            List<string> tokens = new List<string>();
            int startIndex = 0;

            for (int index = 1; index < identifier.Length; index++)
            {
                char current = identifier[index];
                char previous = identifier[index - 1];

                bool startsWord = char.IsUpper(current) && !char.IsUpper(previous);
                bool startsNumber = char.IsDigit(current) && !char.IsDigit(previous);

                if (startsWord || startsNumber)
                {
                    tokens.Add(identifier.Substring(startIndex, index - startIndex));
                    startIndex = index;
                }
            }

            tokens.Add(identifier.Substring(startIndex));
            return tokens;
        }
    }
}
