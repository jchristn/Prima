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
                return new List<TestSuiteDescriptor>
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
                };
            }
        }
    }
}
