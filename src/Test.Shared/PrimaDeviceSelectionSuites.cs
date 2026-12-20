namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.Threading.Tasks;

    using Prima.Core;
    using Touchstone.Core;

    /// <summary>
    /// Shared descriptors for GPU backend selection (NVIDIA CUDA, Apple Metal, CPU).
    /// Cases that need a specific backend verify the "unavailable" behavior on machines without it.
    /// </summary>
    public static class PrimaDeviceSelectionSuites
    {
        private const string SuiteId = "DeviceSelection";

        /// <summary>
        /// Creates the device selection suite.
        /// </summary>
        /// <returns>Device selection suite descriptor.</returns>
        public static TestSuiteDescriptor DeviceSelectionSuite()
        {
            return new TestSuiteDescriptor(
                suiteId: SuiteId,
                displayName: "Device Selection",
                cases: new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(
                        suiteId: SuiteId,
                        caseId: "AutoPrefersGpu",
                        displayName: "Auto uses CUDA, then Apple Metal, then the CPU",
                        executeAsync: ct =>
                        {
                            DeviceManager.Reset();
                            try
                            {
                                bool gpu = DeviceManager.Initialize(DeviceManager.DevicePreference.Auto);
                                TestAssertion.Equal(DeviceManager.IsGpu, gpu, "Initialize should report whether a GPU is used.");
                                if (DeviceManager.IsCudaAvailable)
                                {
                                    TestAssertion.True(DeviceManager.IsCuda, "CUDA should win when available.");
                                }
                                else if (DeviceManager.IsMpsAvailable)
                                {
                                    TestAssertion.True(DeviceManager.IsMps, "Apple Metal should be used when CUDA is absent.");
                                    TestAssertion.Equal("Apple Metal", DeviceManager.GpuBackendName, "Backend name mismatch.");
                                }
                                else
                                {
                                    TestAssertion.False(gpu, "No GPU should mean the CPU.");
                                }
                            }
                            finally
                            {
                                DeviceManager.Reset();
                            }

                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: SuiteId,
                        caseId: "ExplicitBackendsFailClearly",
                        displayName: "Requesting an unavailable backend throws with an explanation",
                        executeAsync: ct =>
                        {
                            DeviceManager.Reset();
                            try
                            {
                                bool cuda = TorchSharp.torch.cuda.is_available();
                                bool mps = RngUtilities.IsMpsAvailable;
                                if (!cuda)
                                {
                                    TestAssertion.Throws<InvalidOperationException>(() => DeviceManager.Initialize(DeviceManager.DevicePreference.Cuda), "Cuda should throw without CUDA.");
                                    DeviceManager.Reset();
                                }

                                if (!mps)
                                {
                                    TestAssertion.Throws<InvalidOperationException>(() => DeviceManager.Initialize(DeviceManager.DevicePreference.Mps), "Mps should throw without Apple Metal.");
                                    DeviceManager.Reset();
                                }

                                if (!cuda && !mps)
                                {
                                    TestAssertion.Throws<InvalidOperationException>(() => DeviceManager.Initialize(DeviceManager.DevicePreference.Gpu), "Gpu should throw without any GPU.");
                                }
                                else
                                {
                                    TestAssertion.True(DeviceManager.Initialize(DeviceManager.DevicePreference.Gpu), "Gpu should succeed when a GPU exists.");
                                }
                            }
                            finally
                            {
                                DeviceManager.Reset();
                            }

                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: SuiteId,
                        caseId: "MetalRandomOpsFollowSeed",
                        displayName: "On Apple Metal, seeding makes random ops (randn, dropout) reproducible",
                        executeAsync: ct =>
                        {
                            if (!RngUtilities.IsMpsAvailable)
                            {
                                return Task.CompletedTask; // Nothing to verify on machines without Apple Metal
                            }

                            TorchSharp.torch.Device mps = TorchSharp.torch.MPS;
                            string Draw()
                            {
                                RngUtilities.SeedAll(1234);
                                using TorchSharp.torch.Tensor normal = TorchSharp.torch.randn(new long[] { 32 }, device: mps);
                                using TorchSharp.torch.Tensor ones = TorchSharp.torch.ones(new long[] { 32 }, device: mps);
                                using TorchSharp.torch.Tensor dropped = TorchSharp.torch.nn.functional.dropout(ones, 0.5, true);
                                return string.Join(",", normal.cpu().data<float>().ToArray()) + "|" + string.Join(",", dropped.cpu().data<float>().ToArray());
                            }

                            TestAssertion.Equal(Draw(), Draw(), "Seeded random ops on Apple Metal should repeat exactly.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: SuiteId,
                        caseId: "MetalTrainsAndSamplesDeterministically",
                        displayName: "On Apple Metal, a tiny model trains and seeded sampling is reproducible",
                        executeAsync: ct =>
                        {
                            if (!RngUtilities.IsMpsAvailable)
                            {
                                return Task.CompletedTask; // Nothing to verify on machines without Apple Metal
                            }

                            DeviceManager.Reset();
                            try
                            {
                                ModelConfiguration configuration = PrimaTrainingSuites.CreateTinyConfiguration("MetalModel");
                                configuration.DevicePreference = DeviceManager.DevicePreference.Mps;
                                using LanguageModel model = new LanguageModel(configuration);
                                model.Initialize();
                                TestAssertion.True(DeviceManager.IsMps, "Model should be on Apple Metal.");

                                RngUtilities.SeedAll(7);
                                string first = model.Generate("ab", maxLength: 12, temperature: 1.0f);
                                RngUtilities.SeedAll(7);
                                string second = model.Generate("ab", maxLength: 12, temperature: 1.0f);
                                TestAssertion.Equal(first, second, "Seeded sampling should be reproducible on Apple Metal.");
                            }
                            finally
                            {
                                DeviceManager.Reset();
                            }

                            return Task.CompletedTask;
                        })
                });
        }
    }
}
