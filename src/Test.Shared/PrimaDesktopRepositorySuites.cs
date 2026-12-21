namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.Json;
    using System.Threading.Tasks;

    using Prima.Workbench.Data;
    using Prima.Workbench.Models;
    using Touchstone.Core;

    /// <summary>
    /// Shared descriptors for desktop repository and migration behavior.
    /// </summary>
    public static class PrimaDesktopRepositorySuites
    {
        /// <summary>
        /// Creates the dataset repository suite.
        /// </summary>
        /// <returns>Dataset repository suite descriptor.</returns>
        public static TestSuiteDescriptor DatasetRepositorySuite()
        {
            return new TestSuiteDescriptor(
                suiteId: "Desktop.DatasetRepository",
                displayName: "Desktop Dataset Repository",
                cases: new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(
                        suiteId: "Desktop.DatasetRepository",
                        caseId: "CreateSearchAndPersist",
                        displayName: "DatasetRepository creates, searches, and persists datasets",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_dataset_create");
                            DatasetRepository repository = CreateDatasetRepository(scope.PathValue);

                            DatasetEntry created = await repository.CreateAsync(new DatasetEntry
                            {
                                Name = "Documentation Corpus",
                                Path = "/data/docs",
                                Format = DatasetFormat.PlainText,
                                Status = DatasetStatus.Valid
                            }).ConfigureAwait(false);

                            DatasetRepository reloaded = CreateDatasetRepository(scope.PathValue);
                            DatasetEntry found = TestAssertion.NotNull(
                                await reloaded.GetByIdAsync(created.Id).ConfigureAwait(false),
                                "Persisted dataset should be found by id.");
                            List<DatasetEntry> searchResults = await reloaded.SearchAsync("documentation", DatasetFormat.PlainText)
                                .ToListAsync(ct)
                                .ConfigureAwait(false);

                            TestAssertion.NotEqual(Guid.Empty, created.Id, "Created dataset id should not be empty.");
                            TestAssertion.Equal("Documentation Corpus", found.Name, "Persisted dataset name mismatch.");
                            TestAssertion.Equal(1, searchResults.Count, "Search should return one matching dataset.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.DatasetRepository",
                        caseId: "UpdateMissingThrows",
                        displayName: "DatasetRepository UpdateAsync rejects unknown datasets",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_dataset_missing_update");
                            DatasetRepository repository = CreateDatasetRepository(scope.PathValue);

                            await TestAssertion.ThrowsAsync<InvalidOperationException>(
                                () => repository.UpdateAsync(new DatasetEntry
                                {
                                    Id = Guid.NewGuid(),
                                    Name = "Missing",
                                    Path = "/missing"
                                }),
                                "UpdateAsync should reject unknown dataset ids.").ConfigureAwait(false);

                            ct.ThrowIfCancellationRequested();
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.DatasetRepository",
                        caseId: "RefreshPlainTextDirectoryStatistics",
                        displayName: "DatasetRepository refreshes plain-text directory statistics",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_dataset_plain_stats");
                            string datasetPath = Path.Combine(scope.PathValue, "dataset");
                            Directory.CreateDirectory(datasetPath);
                            File.WriteAllText(Path.Combine(datasetPath, "a.txt"), "alpha");
                            File.WriteAllText(Path.Combine(datasetPath, "b.md"), "bravo");
                            File.WriteAllText(Path.Combine(datasetPath, ".ignored"), "hidden");

                            DatasetRepository repository = CreateDatasetRepository(scope.PathValue);
                            DatasetEntry dataset = await repository.CreateAsync(new DatasetEntry
                            {
                                Name = "Plain",
                                Path = datasetPath,
                                Format = DatasetFormat.JSONL,
                                IsFile = false
                            }).ConfigureAwait(false);

                            DatasetEntry refreshed = await repository.RefreshStatisticsAsync(dataset.Id).ConfigureAwait(false);

                            ct.ThrowIfCancellationRequested();
                            TestAssertion.Equal(DatasetFormat.PlainText, refreshed.Format, "Plain-text directory should be detected.");
                            TestAssertion.Equal(2, refreshed.FileCount, "Hidden files should be ignored.");
                            TestAssertion.Equal(10L, refreshed.CharacterCount, "Character count should use file sizes.");
                            TestAssertion.Equal(2L, refreshed.EstimatedTokens, "Estimated token count mismatch.");
                            TestAssertion.Equal(1, refreshed.FileTypeBreakdown[".txt"], "Text file type count mismatch.");
                            TestAssertion.Equal(1, refreshed.FileTypeBreakdown[".md"], "Markdown file type count mismatch.");
                            TestAssertion.True(refreshed.LastRefreshed.HasValue, "Refresh should set LastRefreshed.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.DatasetRepository",
                        caseId: "RefreshJsonlFileStatistics",
                        displayName: "DatasetRepository refreshes JSONL split statistics",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_dataset_jsonl_stats");
                            string jsonlPath = Path.Combine(scope.PathValue, "records.jsonl");
                            File.WriteAllText(
                                jsonlPath,
                                "{\"text\":\"train\",\"split\":\"train\"}" + Environment.NewLine +
                                "{\"text\":\"validation\",\"split\":\"validation\"}" + Environment.NewLine +
                                "{\"text\":\"test\",\"split\":\"testing\"}" + Environment.NewLine +
                                "{\"text\":\"default\"}" + Environment.NewLine +
                                "not-json");

                            DatasetRepository repository = CreateDatasetRepository(scope.PathValue);
                            DatasetEntry dataset = await repository.CreateAsync(new DatasetEntry
                            {
                                Name = "Jsonl",
                                Path = jsonlPath,
                                Format = DatasetFormat.PlainText,
                                IsFile = true
                            }).ConfigureAwait(false);

                            DatasetEntry refreshed = await repository.RefreshStatisticsAsync(dataset.Id).ConfigureAwait(false);

                            ct.ThrowIfCancellationRequested();
                            TestAssertion.Equal(DatasetFormat.JSONL, refreshed.Format, "JSONL file should be detected.");
                            TestAssertion.Equal(1, refreshed.FileCount, "Single JSONL file count mismatch.");
                            TestAssertion.Equal(2, refreshed.TrainRecordCount, "Train/default split count mismatch.");
                            TestAssertion.Equal(1, refreshed.ValidationRecordCount, "Validation split count mismatch.");
                            TestAssertion.Equal(1, refreshed.TestRecordCount, "Test split count mismatch.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.DatasetRepository",
                        caseId: "RefreshMissingDatasetThrows",
                        displayName: "DatasetRepository RefreshStatisticsAsync rejects unknown datasets",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_dataset_missing_refresh");
                            DatasetRepository repository = CreateDatasetRepository(scope.PathValue);

                            await TestAssertion.ThrowsAsync<InvalidOperationException>(
                                () => repository.RefreshStatisticsAsync(Guid.NewGuid()),
                                "RefreshStatisticsAsync should reject unknown dataset ids.").ConfigureAwait(false);

                            ct.ThrowIfCancellationRequested();
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.DatasetRepository",
                        caseId: "UsageCountTracksTrainingRuns",
                        displayName: "DatasetRepository usage count tracks linked training runs",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_dataset_usage");
                            PrimaDatabaseStub database = new PrimaDatabaseStub(scope.PathValue);
                            TrainingRunRepository trainingRuns = new TrainingRunRepository(database);
                            DatasetRepository repository = new DatasetRepository(database, trainingRuns);
                            Guid datasetId = Guid.NewGuid();
                            Guid otherDatasetId = Guid.NewGuid();
                            Guid run1 = await trainingRuns.CreateRunAsync("Run 1", "training").ConfigureAwait(false);
                            Guid run2 = await trainingRuns.CreateRunAsync("Run 2", "fine-tune").ConfigureAwait(false);
                            Guid run3 = await trainingRuns.CreateRunAsync("Run 3", "training").ConfigureAwait(false);

                            await trainingRuns.LinkToDatasetAsync(run1, datasetId).ConfigureAwait(false);
                            await trainingRuns.LinkToDatasetAsync(run2, datasetId).ConfigureAwait(false);
                            await trainingRuns.LinkToDatasetAsync(run3, otherDatasetId).ConfigureAwait(false);

                            int usageCount = await repository.GetUsageCountAsync(datasetId).ConfigureAwait(false);

                            ct.ThrowIfCancellationRequested();
                            TestAssertion.Equal(2, usageCount, "Usage count should include only linked runs.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.DatasetRepository",
                        caseId: "DetectFormat",
                        displayName: "DatasetRepository detects file and folder formats",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_dataset_detect");
                            string textPath = Path.Combine(scope.PathValue, "sample.txt");
                            string jsonlPath = Path.Combine(scope.PathValue, "sample.jsonl");
                            string folderPath = Path.Combine(scope.PathValue, "mixed");
                            Directory.CreateDirectory(folderPath);
                            File.WriteAllText(textPath, "plain");
                            File.WriteAllText(jsonlPath, "{\"text\":\"json\"}");
                            File.WriteAllText(Path.Combine(folderPath, "a.jsonl"), "{\"text\":\"json\"}");
                            File.WriteAllText(Path.Combine(folderPath, "b.json"), "{\"text\":\"json\"}");
                            File.WriteAllText(Path.Combine(folderPath, "c.txt"), "plain");

                            DatasetRepository repository = CreateDatasetRepository(scope.PathValue);

                            TestAssertion.Equal(DatasetFormat.PlainText, repository.DetectFormat(textPath, true), "Text file should detect as plain text.");
                            TestAssertion.Equal(DatasetFormat.JSONL, repository.DetectFormat(jsonlPath, true), "JSONL file should detect as JSONL.");
                            TestAssertion.Equal(DatasetFormat.JSONL, repository.DetectFormat(folderPath, false), "JSON-heavy folder should detect as JSONL.");
                            return Task.CompletedTask;
                        })
                });
        }

        /// <summary>
        /// Creates the training-run repository suite.
        /// </summary>
        /// <returns>Training-run repository suite descriptor.</returns>
        public static TestSuiteDescriptor TrainingRunRepositorySuite()
        {
            return new TestSuiteDescriptor(
                suiteId: "Desktop.TrainingRunRepository",
                displayName: "Desktop Training Run Repository",
                cases: new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(
                        suiteId: "Desktop.TrainingRunRepository",
                        caseId: "CreateAndCompleteRun",
                        displayName: "TrainingRunRepository creates and completes runs",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_runs_complete");
                            TrainingRunRepository repository = CreateTrainingRunRepository(scope.PathValue);
                            Guid runId = await repository.CreateRunAsync("Base Run", "training", new { Epochs = 1 }).ConfigureAwait(false);
                            await repository.UpdateLossHistoryAsync(runId, 1.25f).ConfigureAwait(false);
                            await repository.UpdateLossHistoryAsync(runId, 0.75f).ConfigureAwait(false);
                            await repository.CompleteRunAsync(runId, 0.5f).ConfigureAwait(false);

                            TrainingRun run = TestAssertion.NotNull(
                                await repository.GetByIdAsync(runId).ConfigureAwait(false),
                                "Completed run should be found.");

                            ct.ThrowIfCancellationRequested();
                            TestAssertion.Equal("completed", run.Status, "Run status mismatch.");
                            TestAssertion.Equal(0.5f, run.FinalLoss.GetValueOrDefault(), "Final loss mismatch.");
                            TestAssertion.Equal(2, run.LossHistory.Count, "Loss history count mismatch.");
                            TestAssertion.True(run.CompletedAt.HasValue, "Completed run should have completion timestamp.");
                            TestAssertion.True(run.Duration.HasValue, "Completed run should have duration.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.TrainingRunRepository",
                        caseId: "FailRun",
                        displayName: "TrainingRunRepository marks runs as failed",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_runs_fail");
                            TrainingRunRepository repository = CreateTrainingRunRepository(scope.PathValue);
                            Guid runId = await repository.CreateRunAsync("Failed Run", "training").ConfigureAwait(false);

                            await repository.FailRunAsync(runId, "loss diverged").ConfigureAwait(false);
                            TrainingRun run = TestAssertion.NotNull(
                                await repository.GetByIdAsync(runId).ConfigureAwait(false),
                                "Failed run should be found.");

                            ct.ThrowIfCancellationRequested();
                            TestAssertion.Equal("failed", run.Status, "Failed run status mismatch.");
                            TestAssertion.Equal("loss diverged", run.ErrorMessage, "Failure message mismatch.");
                            TestAssertion.True(run.CompletedAt.HasValue, "Failed run should have completion timestamp.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.TrainingRunRepository",
                        caseId: "LinkAndFilterRuns",
                        displayName: "TrainingRunRepository links runs to datasets and models",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_runs_links");
                            TrainingRunRepository repository = CreateTrainingRunRepository(scope.PathValue);
                            Guid datasetId = Guid.NewGuid();
                            Guid modelId = Guid.NewGuid();
                            Guid linkedRun = await repository.CreateRunAsync("Linked", "training").ConfigureAwait(false);
                            Guid otherRun = await repository.CreateRunAsync("Other", "training").ConfigureAwait(false);

                            await repository.LinkToDatasetAsync(linkedRun, datasetId).ConfigureAwait(false);
                            await repository.LinkToOutputModelAsync(linkedRun, modelId).ConfigureAwait(false);
                            await repository.LinkToDatasetAsync(otherRun, Guid.NewGuid()).ConfigureAwait(false);

                            List<TrainingRun> datasetRuns = await repository.GetRunsForDatasetAsync(datasetId).ToListAsync(ct).ConfigureAwait(false);
                            List<TrainingRun> modelRuns = await repository.GetRunsForModelAsync(modelId).ToListAsync(ct).ConfigureAwait(false);

                            TestAssertion.Equal(1, datasetRuns.Count, "Dataset run filter count mismatch.");
                            TestAssertion.Equal(linkedRun, datasetRuns[0].Id, "Dataset run filter id mismatch.");
                            TestAssertion.Equal(1, modelRuns.Count, "Model run filter count mismatch.");
                            TestAssertion.Equal(linkedRun, modelRuns[0].Id, "Model run filter id mismatch.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.TrainingRunRepository",
                        caseId: "GetRecentRuns",
                        displayName: "TrainingRunRepository returns recent runs first",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_runs_recent");
                            TrainingRunRepository repository = CreateTrainingRunRepository(scope.PathValue);
                            await repository.CreateRunAsync("First", "training").ConfigureAwait(false);
                            await Task.Delay(10, ct).ConfigureAwait(false);
                            await repository.CreateRunAsync("Second", "training").ConfigureAwait(false);
                            await Task.Delay(10, ct).ConfigureAwait(false);
                            await repository.CreateRunAsync("Third", "training").ConfigureAwait(false);

                            List<TrainingRun> recent = await repository.GetRecentAsync(2).ToListAsync(ct).ConfigureAwait(false);

                            TestAssertion.Equal(2, recent.Count, "Recent run limit mismatch.");
                            TestAssertion.Equal("Third", recent[0].Name, "Most recent run should be first.");
                            TestAssertion.Equal("Second", recent[1].Name, "Second-most recent run should be second.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.TrainingRunRepository",
                        caseId: "UnknownMutationsAreNoOps",
                        displayName: "TrainingRunRepository ignores mutations for unknown runs",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_runs_unknown");
                            TrainingRunRepository repository = CreateTrainingRunRepository(scope.PathValue);
                            Guid missingId = Guid.NewGuid();

                            await repository.UpdateLossHistoryAsync(missingId, 1.0f).ConfigureAwait(false);
                            await repository.CompleteRunAsync(missingId, 0.5f).ConfigureAwait(false);
                            await repository.FailRunAsync(missingId, "missing").ConfigureAwait(false);
                            await repository.LinkToDatasetAsync(missingId, Guid.NewGuid()).ConfigureAwait(false);
                            await repository.LinkToOutputModelAsync(missingId, Guid.NewGuid()).ConfigureAwait(false);

                            List<TrainingRun> runs = await repository.GetAllAsync().ToListAsync(ct).ConfigureAwait(false);
                            TestAssertion.Equal(0, runs.Count, "Unknown mutations should not create runs.");
                        })
                });
        }

        /// <summary>
        /// Creates the thermal event repository suite.
        /// </summary>
        /// <returns>Thermal event repository suite descriptor.</returns>
        public static TestSuiteDescriptor ThermalEventRepositorySuite()
        {
            return new TestSuiteDescriptor(
                suiteId: "Desktop.ThermalEventRepository",
                displayName: "Desktop Thermal Event Repository",
                cases: new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(
                        suiteId: "Desktop.ThermalEventRepository",
                        caseId: "LogAndFilterEvents",
                        displayName: "ThermalEventRepository logs and filters events",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_thermal_events");
                            ThermalEventRepository repository = CreateThermalEventRepository(scope.PathValue);
                            Guid runId = Guid.NewGuid();
                            Guid warningId = await repository.LogEventAsync("Warning", 78, 150, 1024, "warn", runId).ConfigureAwait(false);
                            await repository.LogEventAsync("critical", 90, 220, 2048, "pause", Guid.NewGuid()).ConfigureAwait(false);

                            List<ThermalEvent> warnings = await repository.GetBySeverityAsync("warning").ToListAsync(ct).ConfigureAwait(false);
                            List<ThermalEvent> runEvents = await repository.GetForTrainingRunAsync(runId).ToListAsync(ct).ConfigureAwait(false);
                            int count = await repository.GetEventCountAsync().ConfigureAwait(false);

                            TestAssertion.Equal(2, count, "Thermal event count mismatch.");
                            TestAssertion.Equal(1, warnings.Count, "Severity filter count mismatch.");
                            TestAssertion.Equal(warningId, warnings[0].Id, "Severity filter id mismatch.");
                            TestAssertion.Equal(1, runEvents.Count, "Training-run event filter count mismatch.");
                            TestAssertion.Equal(runId, runEvents[0].RelatedRunId.GetValueOrDefault(), "Related run id mismatch.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.ThermalEventRepository",
                        caseId: "RecentAndDateRange",
                        displayName: "ThermalEventRepository returns recent and date-range events",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_thermal_recent");
                            DateTime now = DateTime.UtcNow;
                            SeedThermalEvents(
                                scope.PathValue,
                                new List<ThermalEvent>
                                {
                                    new ThermalEvent { Id = Guid.NewGuid(), Severity = "info", Timestamp = now.AddMinutes(-20), Action = "old" },
                                    new ThermalEvent { Id = Guid.NewGuid(), Severity = "warning", Timestamp = now.AddMinutes(-5), Action = "middle" },
                                    new ThermalEvent { Id = Guid.NewGuid(), Severity = "critical", Timestamp = now.AddMinutes(-1), Action = "new" }
                                });
                            ThermalEventRepository repository = CreateThermalEventRepository(scope.PathValue);

                            List<ThermalEvent> recent = await repository.GetRecentAsync(2).ToListAsync(ct).ConfigureAwait(false);
                            List<ThermalEvent> range = await repository.GetByDateRangeAsync(now.AddMinutes(-10), now).ToListAsync(ct).ConfigureAwait(false);

                            TestAssertion.Equal(2, recent.Count, "Recent event limit mismatch.");
                            TestAssertion.Equal("new", recent[0].Action, "Most recent event should be first.");
                            TestAssertion.Equal("middle", recent[1].Action, "Second-most recent event should be second.");
                            TestAssertion.Equal(2, range.Count, "Date range should include middle and new events.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.ThermalEventRepository",
                        caseId: "RetentionPolicy",
                        displayName: "ThermalEventRepository applies retention policy",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_thermal_retention");
                            DateTime now = DateTime.UtcNow;
                            SeedThermalEvents(
                                scope.PathValue,
                                new List<ThermalEvent>
                                {
                                    new ThermalEvent { Id = Guid.NewGuid(), Severity = "warning", Timestamp = now.AddDays(-40), Action = "old" },
                                    new ThermalEvent { Id = Guid.NewGuid(), Severity = "warning", Timestamp = now.AddDays(-2), Action = "new" }
                                });
                            ThermalEventRepository repository = CreateThermalEventRepository(scope.PathValue);

                            int ignored = await repository.ApplyRetentionPolicyAsync(0).ConfigureAwait(false);
                            int deleted = await repository.ApplyRetentionPolicyAsync(30).ConfigureAwait(false);
                            List<ThermalEvent> remaining = await repository.GetAllAsync().ToListAsync(ct).ConfigureAwait(false);

                            TestAssertion.Equal(0, ignored, "Non-positive retention should not delete events.");
                            TestAssertion.Equal(1, deleted, "Retention should delete one old event.");
                            TestAssertion.Equal(1, remaining.Count, "Retention should leave one event.");
                            TestAssertion.Equal("new", remaining[0].Action, "Retention should keep the recent event.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.ThermalEventRepository",
                        caseId: "OldestEventDate",
                        displayName: "ThermalEventRepository reports oldest event date",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_thermal_oldest");
                            ThermalEventRepository emptyRepository = CreateThermalEventRepository(scope.PathValue);
                            DateTime? emptyOldest = await emptyRepository.GetOldestEventDateAsync().ConfigureAwait(false);

                            DateTime old = DateTime.UtcNow.AddDays(-5);
                            SeedThermalEvents(
                                scope.PathValue,
                                new List<ThermalEvent>
                                {
                                    new ThermalEvent { Id = Guid.NewGuid(), Timestamp = DateTime.UtcNow, Action = "new" },
                                    new ThermalEvent { Id = Guid.NewGuid(), Timestamp = old, Action = "old" }
                                });
                            ThermalEventRepository repository = CreateThermalEventRepository(scope.PathValue);
                            DateTime? oldest = await repository.GetOldestEventDateAsync().ConfigureAwait(false);

                            ct.ThrowIfCancellationRequested();
                            TestAssertion.True(!emptyOldest.HasValue, "Empty repository should not have an oldest date.");
                            TestAssertion.True(oldest.HasValue, "Repository should report an oldest date.");
                            TestAssertion.Equal(old, oldest.GetValueOrDefault(), "Oldest event date mismatch.");
                        })
                });
        }

        /// <summary>
        /// Creates the migration service suite.
        /// </summary>
        /// <returns>Migration service suite descriptor.</returns>
        public static TestSuiteDescriptor MigrationSuite()
        {
            return new TestSuiteDescriptor(
                suiteId: "Desktop.Migrations",
                displayName: "Desktop Database Migrations",
                cases: new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(
                        suiteId: "Desktop.Migrations",
                        caseId: "BackupAndRestore",
                        displayName: "DatabaseMigrationService backs up and restores JSON data",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_backup_restore");
                            PrimaDatabaseStub database = new PrimaDatabaseStub(scope.PathValue);
                            SettingsRepository settingsRepository = new SettingsRepository(database);
                            DatabaseMigrationService migrationService = new DatabaseMigrationService(database, settingsRepository);
                            string settingsPath = Path.Combine(scope.PathValue, "settings.json");
                            await File.WriteAllTextAsync(settingsPath, "{\"Version\":\"1.1\",\"Theme\":\"Dark\"}", ct).ConfigureAwait(false);

                            string backupPath = TestAssertion.NotNull(
                                await migrationService.CreateBackupAsync().ConfigureAwait(false),
                                "CreateBackupAsync should return a backup path.");
                            await File.WriteAllTextAsync(settingsPath, "{\"Version\":\"1.1\",\"Theme\":\"Light\"}", ct).ConfigureAwait(false);

                            bool restored = await migrationService.RestoreBackupAsync(backupPath).ConfigureAwait(false);
                            string restoredJson = await File.ReadAllTextAsync(settingsPath, ct).ConfigureAwait(false);

                            TestAssertion.True(restored, "RestoreBackupAsync should succeed for a valid backup.");
                            TestAssertion.True(restoredJson.Contains("\"Dark\"", StringComparison.Ordinal), "Restored settings should match backup content.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.Migrations",
                        caseId: "RestoreMissingBackupReturnsFalse",
                        displayName: "DatabaseMigrationService returns false for missing backups",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_backup_missing");
                            DatabaseMigrationService migrationService = CreateMigrationService(scope.PathValue);
                            bool restored = await migrationService.RestoreBackupAsync(Path.Combine(scope.PathValue, "missing")).ConfigureAwait(false);

                            ct.ThrowIfCancellationRequested();
                            TestAssertion.False(restored, "RestoreBackupAsync should return false for missing backup paths.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.Migrations",
                        caseId: "CleanupBackupsKeepsNewest",
                        displayName: "DatabaseMigrationService cleanup keeps newest backups",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_backup_cleanup");
                            string backupRoot = Path.Combine(scope.PathValue, "backups");
                            Directory.CreateDirectory(Path.Combine(backupRoot, "prima_backup_20000101_000000"));
                            Directory.CreateDirectory(Path.Combine(backupRoot, "prima_backup_20000102_000000"));
                            Directory.CreateDirectory(Path.Combine(backupRoot, "prima_backup_20000103_000000"));

                            DatabaseMigrationService migrationService = CreateMigrationService(scope.PathValue);
                            await migrationService.CleanupBackupsAsync(2).ConfigureAwait(false);
                            string[] backups = await migrationService.GetAvailableBackupsAsync().ConfigureAwait(false);

                            ct.ThrowIfCancellationRequested();
                            TestAssertion.Equal(2, backups.Length, "Cleanup should keep two newest backups.");
                            TestAssertion.True(backups[0].EndsWith("prima_backup_20000103_000000", StringComparison.Ordinal), "Newest backup should be first.");
                            TestAssertion.True(backups[1].EndsWith("prima_backup_20000102_000000", StringComparison.Ordinal), "Second-newest backup should remain.");
                            TestAssertion.False(
                                Directory.Exists(Path.Combine(backupRoot, "prima_backup_20000101_000000")),
                                "Oldest backup should be deleted.");
                        })
                });
        }

        private static DatasetRepository CreateDatasetRepository(string dataPath)
        {
            PrimaDatabaseStub database = new PrimaDatabaseStub(dataPath);
            return new DatasetRepository(database, new TrainingRunRepository(database));
        }

        private static TrainingRunRepository CreateTrainingRunRepository(string dataPath)
        {
            return new TrainingRunRepository(new PrimaDatabaseStub(dataPath));
        }

        private static ThermalEventRepository CreateThermalEventRepository(string dataPath)
        {
            return new ThermalEventRepository(new PrimaDatabaseStub(dataPath));
        }

        private static DatabaseMigrationService CreateMigrationService(string dataPath)
        {
            PrimaDatabaseStub database = new PrimaDatabaseStub(dataPath);
            SettingsRepository settingsRepository = new SettingsRepository(database);
            return new DatabaseMigrationService(database, settingsRepository);
        }

        private static void SeedThermalEvents(string dataPath, List<ThermalEvent> events)
        {
            string path = Path.Combine(dataPath, "thermal_events.json");
            string json = JsonSerializer.Serialize(events, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(path, json);
        }
    }
}
