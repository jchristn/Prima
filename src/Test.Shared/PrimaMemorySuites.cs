namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Runtime.CompilerServices;
    using System.Threading;
    using Prima.Core;
    using TorchSharp;
    using Touchstone.Core;

    /// <summary>
    /// Native memory: nothing that libtorch is still using may be freed by the garbage collector, and nothing may pile up.
    /// </summary>
    public static class PrimaMemorySuites
    {
        private const string _SuiteId = "Memory";

        /// <summary>
        /// Creates the suite.
        /// </summary>
        /// <returns>The suite.</returns>
        public static TestSuiteDescriptor MemorySuite()
        {
            return new TestSuiteDescriptor(
                suiteId: _SuiteId,
                displayName: "Native Memory",
                cases: new List<TestCaseDescriptor>
                {
                    TuiCase.Folder(_SuiteId, "TrainingUsesScopes", "Training leaves no tensor to the garbage collector, however many batches it runs", (folder, token) =>
                    {
                        WriteText(folder);
                        long few = CountUnscoped(folder, 1, token);
                        long many = CountUnscoped(folder, 6, token);
                        TestAssertion.Equal(few, many, "Batches should create tensors only inside a dispose scope.");
                    }),

                    TuiCase.Folder(_SuiteId, "ExportUsesScopes", "Exports and checkpoints leave no tensor to the garbage collector", (folder, token) =>
                    {
                        using LanguageModel model = new LanguageModel(PrimaTrainingSuites.CreateTinyConfiguration("export"));
                        model.Initialize();
                        long before = DisposeScopeManager.Statistics.TensorStatistics.CreatedOutsideScopeCount;
                        model.ExportToGguf(Path.Combine(folder, "model.gguf"));
                        long after = DisposeScopeManager.Statistics.TensorStatistics.CreatedOutsideScopeCount;
                        TestAssertion.True(after - before <= 2, "The export created " + (after - before) + " tensors outside a dispose scope.");
                    }),

                    TuiCase.Plain(_SuiteId, "NumbersOutliveTheCall", "A number passed to libtorch stays until the call is over, and not forever", () =>
                    {
                        using torch.Tensor values = torch.ones(4);
                        WeakReference number = AddTemporary(values);
                        Collect();
                        TestAssertion.True(number.IsAlive, "The number must not be freed right after its handle was read.");
                        for (int i = 0; i < 32; i++)
                        {
                            AddTemporary(values);
                        }

                        Collect();
                        TestAssertion.False(number.IsAlive, "The number should be freed after later calls.");
                    }),

                    TuiCase.Folder(_SuiteId, "TrainingSurvivesCollections", "Training works while the garbage collector runs all the time", (folder, token) =>
                    {
                        WriteText(folder);
                        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(token);
                        Thread collector = new Thread(() =>
                        {
                            while (!stop.IsCancellationRequested)
                            {
                                Collect();
                            }
                        })
                        {
                            IsBackground = true
                        };
                        collector.Start();
                        try
                        {
                            CountUnscoped(folder, 1, token);
                        }
                        finally
                        {
                            stop.Cancel();
                            collector.Join();
                        }
                    })
                });
        }

        private static void WriteText(string folder)
        {
            File.WriteAllText(Path.Combine(folder, "text.txt"), string.Concat(Enumerable.Repeat("The quick brown fox jumps over the lazy dog. ", 8)));
        }

        private static long CountUnscoped(string folder, int epochs, CancellationToken token)
        {
            ModelConfiguration configuration = PrimaTrainingSuites.CreateTinyConfiguration("memory");
            configuration.Epochs = epochs;
            using LanguageModel model = new LanguageModel(configuration);
            model.Initialize();
            long before = DisposeScopeManager.Statistics.TensorStatistics.CreatedOutsideScopeCount;
            model.Train(new TextDataLoader(folder), null, token);
            return DisposeScopeManager.Statistics.TensorStatistics.CreatedOutsideScopeCount - before;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference AddTemporary(torch.Tensor values)
        {
            Scalar number = 0.5f.ToScalar();
            values.add_(number);
            return new WeakReference(number);
        }

        private static void Collect()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
    }
}
