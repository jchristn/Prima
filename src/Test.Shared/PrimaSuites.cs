namespace Test.Shared
{
    using System.Collections.Generic;

    using Touchstone.Core;

    /// <summary>
    /// Central source of truth for all Prima Touchstone test suites.
    /// </summary>
    public static class PrimaSuites
    {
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
                        PrimaCoreSuites.TokenizerSuite(),
                        PrimaCoreDataSuites.DataSuite(),
                        PrimaSafetySuites.SafetySuite(),
                        PrimaTrainingSuites.TrainingWorkflowSuite(),
                        PrimaExportSuites.ExportSuite(),
                        PrimaDesktopSuites.BackgroundTaskSuite(),
                        PrimaDesktopSuites.ModelRepositorySuite(),
                        PrimaDesktopSuites.ConversionJobRepositorySuite(),
                        PrimaDesktopSuites.SettingsRepositorySuite(),
                        PrimaDesktopSuites.ConverterSuite(),
                        PrimaDesktopRepositorySuites.DatasetRepositorySuite(),
                        PrimaDesktopRepositorySuites.TrainingRunRepositorySuite(),
                        PrimaDesktopRepositorySuites.ThermalEventRepositorySuite(),
                        PrimaDesktopRepositorySuites.MigrationSuite(),
                        PrimaDesktopInfrastructureSuites.InfrastructureSuite()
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
                    normalizedCases.Add(
                        new TestCaseDescriptor(
                            suiteId: testCase.SuiteId,
                            caseId: testCase.CaseId,
                            displayName: testCase.TestId,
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
    }
}
