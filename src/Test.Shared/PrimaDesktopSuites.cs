namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Threading.Tasks;

    using Avalonia.Media;
    using Prima.Desktop.Converters;
    using Prima.Workbench.Data;
    using Prima.Workbench.Models;
    using Prima.Workbench.Services;
    using Touchstone.Core;

    /// <summary>
    /// Shared descriptors for Prima desktop infrastructure.
    /// </summary>
    public static class PrimaDesktopSuites
    {
        /// <summary>
        /// Creates the background task service suite.
        /// </summary>
        /// <returns>Background task service suite descriptor.</returns>
        public static TestSuiteDescriptor BackgroundTaskSuite()
        {
            return new TestSuiteDescriptor(
                suiteId: "Desktop.BackgroundTask",
                displayName: "Desktop Background Tasks",
                cases: new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(
                        suiteId: "Desktop.BackgroundTask",
                        caseId: "QueueTaskReturnsTaskId",
                        displayName: "BackgroundTaskService QueueTask returns a task id",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using BackgroundTaskService service = new BackgroundTaskService();
                            Guid taskId = service.QueueTask("Test Task", "Test Description", TaskPriority.Normal, (token, progress) => Task.CompletedTask);
                            TestAssertion.NotEqual(Guid.Empty, taskId, "Queued task id should not be empty.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.BackgroundTask",
                        caseId: "GetTaskReturnsTaskInfo",
                        displayName: "BackgroundTaskService GetTask returns task information",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using BackgroundTaskService service = new BackgroundTaskService();
                            service.PauseQueue();
                            Guid taskId = service.QueueTask("Test Task", "Test Description", TaskPriority.Normal, (token, progress) => Task.CompletedTask);
                            BackgroundTaskInfo task = TestAssertion.NotNull(service.GetTask(taskId), "Queued task should be retrievable.");

                            TestAssertion.Equal("Test Task", task.Name, "Task name mismatch.");
                            TestAssertion.Equal("Test Description", task.Description, "Task description mismatch.");
                            TestAssertion.Equal(TaskPriority.Normal, task.Priority, "Task priority mismatch.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.BackgroundTask",
                        caseId: "CancelPendingTask",
                        displayName: "BackgroundTaskService cancels pending tasks",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using BackgroundTaskService service = new BackgroundTaskService();
                            service.PauseQueue();
                            Guid taskId = service.QueueTask(
                                "Test Task",
                                "Test Description",
                                TaskPriority.Normal,
                                async (token, progress) => await Task.Delay(10000, token).ConfigureAwait(false));

                            bool cancelled = service.CancelTask(taskId);
                            BackgroundTaskInfo task = TestAssertion.NotNull(service.GetTask(taskId), "Cancelled task should remain visible.");

                            TestAssertion.True(cancelled, "CancelTask should return true.");
                            TestAssertion.Equal(BackgroundTaskStatus.Cancelled, task.Status, "Pending task should be cancelled.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.BackgroundTask",
                        caseId: "MoveTaskUp",
                        displayName: "BackgroundTaskService MoveTaskUp increases priority",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using BackgroundTaskService service = new BackgroundTaskService();
                            service.PauseQueue();
                            Guid taskId = service.QueueTask("Test Task", "Test Description", TaskPriority.Low, (token, progress) => Task.CompletedTask);

                            bool moved = service.MoveTaskUp(taskId);
                            BackgroundTaskInfo task = TestAssertion.NotNull(service.GetTask(taskId), "Moved task should be retrievable.");

                            TestAssertion.True(moved, "MoveTaskUp should return true.");
                            TestAssertion.Equal(TaskPriority.Normal, task.Priority, "MoveTaskUp should increase priority to normal.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.BackgroundTask",
                        caseId: "MoveTaskDown",
                        displayName: "BackgroundTaskService MoveTaskDown decreases priority",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using BackgroundTaskService service = new BackgroundTaskService();
                            service.PauseQueue();
                            Guid taskId = service.QueueTask("Test Task", "Test Description", TaskPriority.High, (token, progress) => Task.CompletedTask);

                            bool moved = service.MoveTaskDown(taskId);
                            BackgroundTaskInfo task = TestAssertion.NotNull(service.GetTask(taskId), "Moved task should be retrievable.");

                            TestAssertion.True(moved, "MoveTaskDown should return true.");
                            TestAssertion.Equal(TaskPriority.Normal, task.Priority, "MoveTaskDown should decrease priority to normal.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.BackgroundTask",
                        caseId: "QueuedTaskCount",
                        displayName: "BackgroundTaskService QueuedTaskCount reflects pending tasks",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using BackgroundTaskService service = new BackgroundTaskService();
                            service.PauseQueue();

                            service.QueueTask("Task1", "Desc", TaskPriority.Normal, (token, progress) => Task.CompletedTask);
                            service.QueueTask("Task2", "Desc", TaskPriority.Normal, (token, progress) => Task.CompletedTask);
                            service.QueueTask("Task3", "Desc", TaskPriority.Normal, (token, progress) => Task.CompletedTask);

                            TestAssertion.Equal(3, service.QueuedTaskCount, "QueuedTaskCount should reflect pending task count.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.BackgroundTask",
                        caseId: "CancelAllPending",
                        displayName: "BackgroundTaskService cancels all pending tasks",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using BackgroundTaskService service = new BackgroundTaskService();
                            service.PauseQueue();

                            service.QueueTask("Task1", "Desc", TaskPriority.Normal, (token, progress) => Task.CompletedTask);
                            service.QueueTask("Task2", "Desc", TaskPriority.Normal, (token, progress) => Task.CompletedTask);
                            service.QueueTask("Task3", "Desc", TaskPriority.Normal, (token, progress) => Task.CompletedTask);

                            service.CancelAllPending();

                            TestAssertion.Equal(0, service.QueuedTaskCount, "QueuedTaskCount should be zero after cancelling pending tasks.");
                            foreach (BackgroundTaskInfo task in service.GetAllTasks())
                            {
                                TestAssertion.Equal(BackgroundTaskStatus.Cancelled, task.Status, "All pending tasks should be cancelled.");
                            }

                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.BackgroundTask",
                        caseId: "ExecuteTaskCompletesSuccessfully",
                        displayName: "BackgroundTaskService completes a queued task",
                        executeAsync: async ct =>
                        {
                            bool completed = false;
                            using BackgroundTaskService service = new BackgroundTaskService();
                            Guid taskId = service.QueueTask(
                                "Test Task",
                                "Test Description",
                                TaskPriority.Normal,
                                async (token, progress) =>
                                {
                                    await Task.Delay(50, token).ConfigureAwait(false);
                                    completed = true;
                                });

                            await Task.Delay(500, ct).ConfigureAwait(false);

                            BackgroundTaskInfo task = TestAssertion.NotNull(service.GetTask(taskId), "Completed task should be retrievable.");
                            TestAssertion.True(completed, "Queued task delegate should complete.");
                            TestAssertion.Equal(BackgroundTaskStatus.Completed, task.Status, "Task status should be completed.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.BackgroundTask",
                        caseId: "ExecuteTaskReportsProgress",
                        displayName: "BackgroundTaskService reports progress",
                        executeAsync: async ct =>
                        {
                            float reportedProgress = 0;
                            using BackgroundTaskService service = new BackgroundTaskService();
                            service.QueueTask(
                                "Test Task",
                                "Test Description",
                                TaskPriority.Normal,
                                async (token, progress) =>
                                {
                                    progress.Report((0.5f, "Halfway"));
                                    await Task.Delay(50, token).ConfigureAwait(false);
                                    progress.Report((1.0f, "Done"));
                                },
                                (progress, message) => reportedProgress = progress);

                            await Task.Delay(500, ct).ConfigureAwait(false);

                            TestAssertion.Equal(1.0f, reportedProgress, "Progress callback should receive final progress.");
                        })
                });
        }

        /// <summary>
        /// Creates the model repository suite.
        /// </summary>
        /// <returns>Model repository suite descriptor.</returns>
        public static TestSuiteDescriptor ModelRepositorySuite()
        {
            return new TestSuiteDescriptor(
                suiteId: "Desktop.ModelRepository",
                displayName: "Desktop Model Repository",
                cases: new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(
                        suiteId: "Desktop.ModelRepository",
                        caseId: "CreateAsync",
                        displayName: "ModelRepository creates a model",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_models_create");
                            ModelRepository repository = CreateModelRepository(scope.PathValue);
                            ModelEntry created = await repository.CreateAsync(new ModelEntry
                            {
                                Name = "TestModel",
                                FilePath = "/path/to/model.bin",
                                Format = ModelFormat.PrimaBinary,
                                Status = ModelStatus.Ready
                            }).ConfigureAwait(false);

                            ct.ThrowIfCancellationRequested();
                            TestAssertion.NotEqual(Guid.Empty, created.Id, "Created model id should not be empty.");
                            TestAssertion.Equal("TestModel", created.Name, "Created model name mismatch.");
                            TestAssertion.True(created.CreatedAt > DateTime.MinValue, "Created timestamp should be assigned.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.ModelRepository",
                        caseId: "GetByIdAsync",
                        displayName: "ModelRepository gets a model by id",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_models_get");
                            ModelRepository repository = CreateModelRepository(scope.PathValue);
                            ModelEntry model = await repository.CreateAsync(new ModelEntry
                            {
                                Name = "TestModel",
                                FilePath = "/path/to/model.bin",
                                Format = ModelFormat.PrimaBinary
                            }).ConfigureAwait(false);

                            ModelEntry found = TestAssertion.NotNull(await repository.GetByIdAsync(model.Id).ConfigureAwait(false), "Model should be found by id.");

                            ct.ThrowIfCancellationRequested();
                            TestAssertion.Equal(model.Id, found.Id, "Found model id mismatch.");
                            TestAssertion.Equal("TestModel", found.Name, "Found model name mismatch.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.ModelRepository",
                        caseId: "GetByIdUnknown",
                        displayName: "ModelRepository returns null for unknown id",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_models_missing");
                            ModelRepository repository = CreateModelRepository(scope.PathValue);
                            ModelEntry? found = await repository.GetByIdAsync(Guid.NewGuid()).ConfigureAwait(false);

                            ct.ThrowIfCancellationRequested();
                            TestAssertion.True(found == null, "Unknown model id should return null.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.ModelRepository",
                        caseId: "DeleteAsync",
                        displayName: "ModelRepository deletes a model",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_models_delete");
                            ModelRepository repository = CreateModelRepository(scope.PathValue);
                            ModelEntry model = await repository.CreateAsync(new ModelEntry
                            {
                                Name = "TestModel",
                                FilePath = "/path/to/model.bin"
                            }).ConfigureAwait(false);

                            await repository.DeleteAsync(model.Id).ConfigureAwait(false);
                            ModelEntry? found = await repository.GetByIdAsync(model.Id).ConfigureAwait(false);

                            ct.ThrowIfCancellationRequested();
                            TestAssertion.True(found == null, "Deleted model should not be found.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.ModelRepository",
                        caseId: "Tags",
                        displayName: "ModelRepository adds, removes, and lists tags",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_models_tags");
                            ModelRepository repository = CreateModelRepository(scope.PathValue);
                            ModelEntry model = await repository.CreateAsync(new ModelEntry
                            {
                                Name = "TestModel",
                                FilePath = "/path/to/model.bin",
                                Tags = new List<string> { "draft" }
                            }).ConfigureAwait(false);

                            await repository.AddTagAsync(model.Id, "experimental").ConfigureAwait(false);
                            ModelEntry updated = TestAssertion.NotNull(await repository.GetByIdAsync(model.Id).ConfigureAwait(false), "Tagged model should be found.");
                            TestAssertion.Contains("experimental", updated.Tags, "Added tag should be present.");

                            await repository.RemoveTagAsync(model.Id, "experimental").ConfigureAwait(false);
                            ModelEntry removed = TestAssertion.NotNull(await repository.GetByIdAsync(model.Id).ConfigureAwait(false), "Model should be found after removing tag.");
                            TestAssertion.False(removed.Tags.Contains("experimental"), "Removed tag should not be present.");
                            TestAssertion.Contains("draft", removed.Tags, "Existing tag should remain.");

                            List<string> tags = await repository.GetAllTagsAsync().ConfigureAwait(false);
                            ct.ThrowIfCancellationRequested();
                            TestAssertion.Contains("draft", tags, "GetAllTagsAsync should include existing tag.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.ModelRepository",
                        caseId: "GetByTagAsync",
                        displayName: "ModelRepository gets models by tag",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_models_by_tag");
                            ModelRepository repository = CreateModelRepository(scope.PathValue);
                            await repository.CreateAsync(new ModelEntry { Name = "Model1", FilePath = "/path/1.bin", Tags = new List<string> { "experimental" } }).ConfigureAwait(false);
                            await repository.CreateAsync(new ModelEntry { Name = "Model2", FilePath = "/path/2.bin", Tags = new List<string> { "production" } }).ConfigureAwait(false);
                            await repository.CreateAsync(new ModelEntry { Name = "Model3", FilePath = "/path/3.bin", Tags = new List<string> { "experimental" } }).ConfigureAwait(false);

                            List<ModelEntry> experimental = await repository.GetByTagAsync("experimental").ToListAsync(ct).ConfigureAwait(false);

                            TestAssertion.Equal(2, experimental.Count, "Two experimental models should be returned.");
                            foreach (ModelEntry model in experimental)
                            {
                                TestAssertion.Contains("experimental", model.Tags, "Returned model should contain searched tag.");
                            }
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.ModelRepository",
                        caseId: "GetDerivedModelsAsync",
                        displayName: "ModelRepository gets derived models",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_models_derived");
                            ModelRepository repository = CreateModelRepository(scope.PathValue);
                            ModelEntry baseModel = await repository.CreateAsync(new ModelEntry { Name = "BaseModel", FilePath = "/path/base.bin" }).ConfigureAwait(false);
                            await repository.CreateAsync(new ModelEntry { Name = "DerivedModel1", FilePath = "/path/derived1.bin", BaseModelId = baseModel.Id }).ConfigureAwait(false);
                            await repository.CreateAsync(new ModelEntry { Name = "DerivedModel2", FilePath = "/path/derived2.bin", BaseModelId = baseModel.Id }).ConfigureAwait(false);

                            List<ModelEntry> derived = await repository.GetDerivedModelsAsync(baseModel.Id).ToListAsync(ct).ConfigureAwait(false);

                            TestAssertion.Equal(2, derived.Count, "Two derived models should be returned.");
                            foreach (ModelEntry model in derived)
                            {
                                TestAssertion.Equal(baseModel.Id, model.BaseModelId.GetValueOrDefault(), "Derived model base id mismatch.");
                            }
                        })
                });
        }

        /// <summary>
        /// Creates the conversion job repository suite.
        /// </summary>
        /// <returns>Conversion job repository suite descriptor.</returns>
        public static TestSuiteDescriptor ConversionJobRepositorySuite()
        {
            return new TestSuiteDescriptor(
                suiteId: "Desktop.ConversionJobRepository",
                displayName: "Desktop Conversion Job Repository",
                cases: new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(
                        suiteId: "Desktop.ConversionJobRepository",
                        caseId: "CreateJobAsync",
                        displayName: "ConversionJobRepository creates a job",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_jobs_create");
                            ConversionJobRepository repository = CreateConversionJobRepository(scope.PathValue);
                            Guid jobId = await repository.CreateJobAsync("/path/source.bin", "/path/target.gguf", "PrimaBinary", "GGUF").ConfigureAwait(false);
                            ConversionJob job = TestAssertion.NotNull(await repository.GetByIdAsync(jobId).ConfigureAwait(false), "Created job should be retrievable.");

                            ct.ThrowIfCancellationRequested();
                            TestAssertion.NotEqual(Guid.Empty, jobId, "Created job id should not be empty.");
                            TestAssertion.Equal("pending", job.Status, "New job status mismatch.");
                            TestAssertion.Equal("/path/source.bin", job.SourcePath, "Source path mismatch.");
                            TestAssertion.Equal("/path/target.gguf", job.TargetPath, "Target path mismatch.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.ConversionJobRepository",
                        caseId: "CompleteJobAsync",
                        displayName: "ConversionJobRepository completes a job",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_jobs_complete");
                            ConversionJobRepository repository = CreateConversionJobRepository(scope.PathValue);
                            Guid jobId = await repository.CreateJobAsync("/path/source.bin", "/path/target.gguf", "PrimaBinary", "GGUF").ConfigureAwait(false);

                            await repository.CompleteJobAsync(jobId, 1024 * 1024).ConfigureAwait(false);
                            ConversionJob job = TestAssertion.NotNull(await repository.GetByIdAsync(jobId).ConfigureAwait(false), "Completed job should be retrievable.");

                            ct.ThrowIfCancellationRequested();
                            TestAssertion.Equal("completed", job.Status, "Completed job status mismatch.");
                            TestAssertion.Equal(1024 * 1024, job.OutputSize.GetValueOrDefault(), "Output size mismatch.");
                            TestAssertion.True(job.CompletedAt.HasValue, "CompletedAt should be assigned.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.ConversionJobRepository",
                        caseId: "FailJobAsync",
                        displayName: "ConversionJobRepository fails a job",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_jobs_fail");
                            ConversionJobRepository repository = CreateConversionJobRepository(scope.PathValue);
                            Guid jobId = await repository.CreateJobAsync("/path/source.bin", "/path/target.gguf", "PrimaBinary", "GGUF").ConfigureAwait(false);

                            await repository.FailJobAsync(jobId, "Conversion failed: out of memory").ConfigureAwait(false);
                            ConversionJob job = TestAssertion.NotNull(await repository.GetByIdAsync(jobId).ConfigureAwait(false), "Failed job should be retrievable.");

                            ct.ThrowIfCancellationRequested();
                            TestAssertion.Equal("failed", job.Status, "Failed job status mismatch.");
                            TestAssertion.Equal("Conversion failed: out of memory", job.ErrorMessage, "Failure message mismatch.");
                            TestAssertion.True(job.CompletedAt.HasValue, "CompletedAt should be assigned.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.ConversionJobRepository",
                        caseId: "GetPendingAsync",
                        displayName: "ConversionJobRepository returns only pending jobs",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_jobs_pending");
                            ConversionJobRepository repository = CreateConversionJobRepository(scope.PathValue);
                            Guid job1 = await repository.CreateJobAsync("/a.bin", "/a.gguf", "PrimaBinary", "GGUF").ConfigureAwait(false);
                            Guid job2 = await repository.CreateJobAsync("/b.bin", "/b.gguf", "PrimaBinary", "GGUF").ConfigureAwait(false);
                            Guid job3 = await repository.CreateJobAsync("/c.bin", "/c.gguf", "PrimaBinary", "GGUF").ConfigureAwait(false);
                            await repository.CompleteJobAsync(job1, 1000).ConfigureAwait(false);
                            await repository.FailJobAsync(job3, "Error").ConfigureAwait(false);

                            List<ConversionJob> pending = await repository.GetPendingAsync().ToListAsync(ct).ConfigureAwait(false);

                            TestAssertion.Equal(1, pending.Count, "Only one job should remain pending.");
                            TestAssertion.Equal(job2, pending[0].Id, "Pending job id mismatch.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.ConversionJobRepository",
                        caseId: "GetRecentJobsAsync",
                        displayName: "ConversionJobRepository returns recent jobs first",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_jobs_recent");
                            ConversionJobRepository repository = CreateConversionJobRepository(scope.PathValue);
                            await repository.CreateJobAsync("/a.bin", "/a.gguf", "PrimaBinary", "GGUF").ConfigureAwait(false);
                            await Task.Delay(10, ct).ConfigureAwait(false);
                            await repository.CreateJobAsync("/b.bin", "/b.gguf", "PrimaBinary", "GGUF").ConfigureAwait(false);
                            await Task.Delay(10, ct).ConfigureAwait(false);
                            await repository.CreateJobAsync("/c.bin", "/c.gguf", "PrimaBinary", "GGUF").ConfigureAwait(false);

                            List<ConversionJob> recent = await repository.GetRecentJobsAsync(2).ToListAsync(ct).ConfigureAwait(false);

                            TestAssertion.Equal(2, recent.Count, "Recent job limit mismatch.");
                            TestAssertion.Equal("/c.bin", recent[0].SourcePath, "Most recent job should be first.");
                            TestAssertion.Equal("/b.bin", recent[1].SourcePath, "Second-most recent job should be second.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.ConversionJobRepository",
                        caseId: "GetAllAsync",
                        displayName: "ConversionJobRepository returns all jobs",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_jobs_all");
                            ConversionJobRepository repository = CreateConversionJobRepository(scope.PathValue);
                            await repository.CreateJobAsync("/a.bin", "/a.gguf", "PrimaBinary", "GGUF").ConfigureAwait(false);
                            await repository.CreateJobAsync("/b.bin", "/b.gguf", "PrimaBinary", "GGUF").ConfigureAwait(false);
                            await repository.CreateJobAsync("/c.bin", "/c.gguf", "PrimaBinary", "GGUF").ConfigureAwait(false);

                            List<ConversionJob> all = await repository.GetAllAsync().ToListAsync(ct).ConfigureAwait(false);

                            TestAssertion.Equal(3, all.Count, "All job count mismatch.");
                        })
                });
        }

        /// <summary>
        /// Creates the settings repository suite.
        /// </summary>
        /// <returns>Settings repository suite descriptor.</returns>
        public static TestSuiteDescriptor SettingsRepositorySuite()
        {
            return new TestSuiteDescriptor(
                suiteId: "Desktop.SettingsRepository",
                displayName: "Desktop Settings Repository",
                cases: new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(
                        suiteId: "Desktop.SettingsRepository",
                        caseId: "LoadDefaults",
                        displayName: "SettingsRepository loads defaults when no file exists",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_settings_defaults");
                            SettingsRepository repository = CreateSettingsRepository(scope.PathValue);
                            AppSettings settings = await repository.LoadAsync().ConfigureAwait(false);

                            ct.ThrowIfCancellationRequested();
                            TestAssertion.Equal("Default", settings.Theme, "Default theme mismatch.");
                            TestAssertion.Equal("Blue", settings.AccentColor, "Default accent color mismatch.");
                            TestAssertion.Equal("Balanced", settings.DefaultSafetyMode, "Default safety mode mismatch.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.SettingsRepository",
                        caseId: "SaveAndLoad",
                        displayName: "SettingsRepository persists settings",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_settings_save");
                            SettingsRepository repository = CreateSettingsRepository(scope.PathValue);
                            AppSettings settings = new AppSettings
                            {
                                Theme = "Dark",
                                AccentColor = "Purple",
                                DefaultDevice = "GPU"
                            };

                            await repository.SaveAsync(settings).ConfigureAwait(false);
                            AppSettings loaded = await repository.LoadAsync().ConfigureAwait(false);

                            ct.ThrowIfCancellationRequested();
                            TestAssertion.Equal("Dark", loaded.Theme, "Persisted theme mismatch.");
                            TestAssertion.Equal("Purple", loaded.AccentColor, "Persisted accent color mismatch.");
                            TestAssertion.Equal("GPU", loaded.DefaultDevice, "Persisted default device mismatch.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.SettingsRepository",
                        caseId: "LoadMigratesOldSettings",
                        displayName: "SettingsRepository migrates old settings",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_settings_migrate");
                            string settingsPath = Path.Combine(scope.PathValue, "settings.json");
                            await File.WriteAllTextAsync(
                                settingsPath,
                                "{ \"Version\": \"1.0\", \"Theme\": \"Light\", \"WarningTemperature\": 0, \"ThrottleTemperature\": 0, \"CriticalTemperature\": 0 }",
                                ct).ConfigureAwait(false);

                            SettingsRepository repository = CreateSettingsRepository(scope.PathValue);
                            AppSettings settings = await repository.LoadAsync().ConfigureAwait(false);

                            TestAssertion.Equal("1.1", settings.Version, "Migrated settings version mismatch.");
                            TestAssertion.Equal(75, settings.WarningTemperature, "Migrated warning temperature mismatch.");
                            TestAssertion.Equal(80, settings.ThrottleTemperature, "Migrated throttle temperature mismatch.");
                            TestAssertion.Equal(85, settings.CriticalTemperature, "Migrated critical temperature mismatch.");
                            TestAssertion.True(settings.EnableThermalLogging, "Migrated settings should enable thermal logging.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.SettingsRepository",
                        caseId: "RecentModels",
                        displayName: "AppSettings tracks recent models",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_settings_recent");
                            SettingsRepository repository = CreateSettingsRepository(scope.PathValue);
                            AppSettings settings = await repository.LoadAsync().ConfigureAwait(false);

                            settings.AddRecentModel("/path/to/model1.bin", "Model 1");
                            settings.AddRecentModel("/path/to/model2.bin", "Model 2");
                            await repository.SaveAsync(settings).ConfigureAwait(false);

                            AppSettings loaded = await repository.LoadAsync().ConfigureAwait(false);
                            ct.ThrowIfCancellationRequested();

                            TestAssertion.Equal(2, loaded.RecentModels.Count, "Recent model count mismatch.");
                            TestAssertion.Equal("/path/to/model2.bin", loaded.RecentModels[0].Path, "Most recent model should be first.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.SettingsRepository",
                        caseId: "RecentModelsNoDuplicate",
                        displayName: "AppSettings updates duplicate recent model entries",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_settings_no_duplicate");
                            SettingsRepository repository = CreateSettingsRepository(scope.PathValue);
                            AppSettings settings = await repository.LoadAsync().ConfigureAwait(false);

                            settings.AddRecentModel("/path/to/model.bin", "Model");
                            settings.AddRecentModel("/path/to/model.bin", "Model Updated");
                            await repository.SaveAsync(settings).ConfigureAwait(false);

                            AppSettings loaded = await repository.LoadAsync().ConfigureAwait(false);
                            ct.ThrowIfCancellationRequested();

                            TestAssertion.Equal(1, loaded.RecentModels.Count, "Duplicate recent model should be collapsed.");
                            TestAssertion.Equal("Model Updated", loaded.RecentModels[0].Name, "Duplicate recent model should update name.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.SettingsRepository",
                        caseId: "RecentModelsLimit",
                        displayName: "AppSettings limits recent model entries",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_settings_recent_limit");
                            SettingsRepository repository = CreateSettingsRepository(scope.PathValue);
                            AppSettings settings = await repository.LoadAsync().ConfigureAwait(false);

                            for (int index = 0; index < 15; index++)
                            {
                                settings.AddRecentModel("/path/to/model" + index + ".bin", "Model " + index);
                            }

                            await repository.SaveAsync(settings).ConfigureAwait(false);
                            AppSettings loaded = await repository.LoadAsync().ConfigureAwait(false);
                            ct.ThrowIfCancellationRequested();

                            TestAssertion.Equal(10, loaded.RecentModels.Count, "Recent model list should be capped at ten entries.");
                        })
                });
        }

        /// <summary>
        /// Creates the desktop converter suite.
        /// </summary>
        /// <returns>Desktop converter suite descriptor.</returns>
        public static TestSuiteDescriptor ConverterSuite()
        {
            return new TestSuiteDescriptor(
                suiteId: "Desktop.Converters",
                displayName: "Desktop Converters",
                cases: new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(
                        suiteId: "Desktop.Converters",
                        caseId: "TemperatureToColorCool",
                        displayName: "TemperatureToColorConverter returns green for cool temperatures",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            AssertTemperatureColor(30, TemperatureColorKind.Green);
                            AssertTemperatureColor(65, TemperatureColorKind.Green);
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.Converters",
                        caseId: "TemperatureToColorWarning",
                        displayName: "TemperatureToColorConverter returns orange for warning temperatures",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            AssertTemperatureColor(75, TemperatureColorKind.Orange);
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.Converters",
                        caseId: "TemperatureToColorThrottle",
                        displayName: "TemperatureToColorConverter returns throttle color",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            AssertTemperatureColor(80, TemperatureColorKind.Orange);
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.Converters",
                        caseId: "TemperatureToColorCritical",
                        displayName: "TemperatureToColorConverter returns red for critical temperatures",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            AssertTemperatureColor(85, TemperatureColorKind.Red);
                            AssertTemperatureColor(95, TemperatureColorKind.Red);
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.Converters",
                        caseId: "TemperatureToColorInvalidValues",
                        displayName: "TemperatureToColorConverter returns gray for invalid values",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            TemperatureToColorConverter converter = new TemperatureToColorConverter();
                            ISolidColorBrush nullBrush = TestAssertion.IsType<ISolidColorBrush>(
                                converter.Convert(null, typeof(IBrush), null, CultureInfo.InvariantCulture),
                                "Null temperature should return a brush.");
                            ISolidColorBrush invalidBrush = TestAssertion.IsType<ISolidColorBrush>(
                                converter.Convert("invalid", typeof(IBrush), null, CultureInfo.InvariantCulture),
                                "Invalid temperature should return a brush.");

                            TestAssertion.Equal(Brushes.Gray.Color, nullBrush.Color, "Null temperature should return gray.");
                            TestAssertion.Equal(Brushes.Gray.Color, invalidBrush.Color, "Invalid temperature should return gray.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.Converters",
                        caseId: "TemperatureToColorConvertBackThrows",
                        displayName: "TemperatureToColorConverter ConvertBack throws",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            TemperatureToColorConverter converter = new TemperatureToColorConverter();

                            try
                            {
                                converter.ConvertBack(null, typeof(int), null, CultureInfo.InvariantCulture);
                            }
                            catch (NotImplementedException)
                            {
                                return Task.CompletedTask;
                            }

                            throw new InvalidOperationException("ConvertBack should throw NotImplementedException.");
                        })
                });
        }

        private static ModelRepository CreateModelRepository(string dataPath)
        {
            return new ModelRepository(new PrimaDatabaseStub(dataPath));
        }

        private static ConversionJobRepository CreateConversionJobRepository(string dataPath)
        {
            return new ConversionJobRepository(new PrimaDatabaseStub(dataPath));
        }

        private static SettingsRepository CreateSettingsRepository(string dataPath)
        {
            return new SettingsRepository(new PrimaDatabaseStub(dataPath));
        }

        private static void AssertTemperatureColor(int temperature, TemperatureColorKind expectedColor)
        {
            TemperatureToColorConverter converter = new TemperatureToColorConverter();
            SolidColorBrush brush = TestAssertion.IsType<SolidColorBrush>(
                converter.Convert(temperature, typeof(IBrush), null, CultureInfo.InvariantCulture),
                "Temperature conversion should return a SolidColorBrush.");
            Color color = brush.Color;

            switch (expectedColor)
            {
                case TemperatureColorKind.Green:
                    TestAssertion.True(color.G > color.R, "Expected green color for temperature " + temperature + ".");
                    break;
                case TemperatureColorKind.Orange:
                    TestAssertion.True(color.R > color.G && color.G >= 50, "Expected orange color for temperature " + temperature + ".");
                    break;
                case TemperatureColorKind.Red:
                    TestAssertion.True(color.R > color.G, "Expected red color for temperature " + temperature + ".");
                    break;
            }
        }
    }
}
