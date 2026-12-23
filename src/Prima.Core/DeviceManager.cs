using TorchSharp;
using static TorchSharp.torch;

namespace Prima.Core
{
    /// <summary>
    /// Manages compute device selection (NVIDIA CUDA, Apple Metal, or CPU) with automatic detection and safe fallback.
    /// </summary>
    public static class DeviceManager
    {
        private static bool _initialized = false;
        private static readonly object _lock = new();
        private static DevicePreference _preference;
        private static int _minMemoryMb;
        private static int _loadedModels;

        /// <summary>
        /// Device preference options.
        /// </summary>
        /// <remarks>New members are appended so values stored in existing model metadata keep their meaning.</remarks>
        public enum DevicePreference
        {
            /// <summary>Automatically select the best available device: CUDA, then Apple Metal, then CPU.</summary>
            Auto,
            /// <summary>Force NVIDIA CUDA (throws if unavailable).</summary>
            Cuda,
            /// <summary>Force CPU usage.</summary>
            Cpu,
            /// <summary>Force Apple Metal (MPS) on Apple silicon (throws if unavailable).</summary>
            Mps,
            /// <summary>Require any supported GPU (CUDA or Apple Metal); throws if none is available.</summary>
            Gpu
        }

        /// <summary>
        /// The currently active device for tensor operations.
        /// </summary>
        public static Device CurrentDevice { get; private set; } = CPU;

        /// <summary>
        /// Whether a CUDA-capable GPU is available.
        /// </summary>
        public static bool IsCudaAvailable { get; private set; } = false;

        /// <summary>
        /// Whether Apple's Metal Performance Shaders (MPS) backend is available (Apple silicon Macs).
        /// </summary>
        public static bool IsMpsAvailable { get; private set; } = false;

        /// <summary>
        /// Whether the current device is a GPU (CUDA or Apple Metal).
        /// </summary>
        public static bool IsGpu => CurrentDevice.type == DeviceType.CUDA || CurrentDevice.type == DeviceType.MPS;

        /// <summary>
        /// Whether the current device is an NVIDIA CUDA GPU.
        /// </summary>
        public static bool IsCuda => CurrentDevice.type == DeviceType.CUDA;

        /// <summary>
        /// Whether the current device is Apple Metal (MPS).
        /// </summary>
        public static bool IsMps => CurrentDevice.type == DeviceType.MPS;

        /// <summary>
        /// Name of the GPU backend in use ("NVIDIA CUDA" or "Apple Metal"), or null on CPU.
        /// </summary>
        public static string? GpuBackendName => CurrentDevice.type switch
        {
            DeviceType.CUDA => "NVIDIA CUDA",
            DeviceType.MPS => "Apple Metal",
            _ => null
        };

        /// <summary>
        /// Human-readable description of the current device.
        /// </summary>
        public static string DeviceDescription { get; private set; } = "CPU";

        /// <summary>
        /// Dedicated GPU memory in bytes (0 on CPU, and on Apple silicon where memory is shared with the CPU).
        /// </summary>
        public static long GpuMemoryBytes { get; private set; } = 0;

        /// <summary>
        /// Initialize device management. Safe to call multiple times.
        /// </summary>
        /// <param name="preference">Device preference setting.</param>
        /// <param name="minMemoryMb">Minimum dedicated GPU memory required in MB (default 512MB; CUDA only).</param>
        /// <returns>True if a GPU (CUDA or Apple Metal) is being used, false for CPU.</returns>
        public static bool Initialize(
            DevicePreference preference = DevicePreference.Auto,
            int minMemoryMb = 512)
        {
            lock (_lock)
            {
                if (_initialized)
                    return IsGpu;

                // Programs call this first thing in Main; calling it again here does nothing, and covers hosts that did not.
                Prima.Core.Gpu.GpuSupport.Activate();

                _preference = preference;
                _minMemoryMb = minMemoryMb;

                // Check for environment variable override
                var forceCpu = Environment.GetEnvironmentVariable("FORCE_CPU");
                if (forceCpu == "true" || forceCpu == "1")
                {
                    SetCpuDevice("Forced by FORCE_CPU environment variable");
                    _initialized = true;
                    return false;
                }

                IsCudaAvailable = SafeProbe(() => cuda.is_available());
                IsMpsAvailable = SafeProbe(() => mps_is_available());

                if (preference == DevicePreference.Cpu)
                {
                    SetCpuDevice("User requested CPU");
                    _initialized = true;
                    return false;
                }

                var failures = new List<string>();

                // CUDA first (Auto, Cuda, Gpu)
                if (preference is DevicePreference.Auto or DevicePreference.Cuda or DevicePreference.Gpu)
                {
                    if (TryUseCuda(preference, minMemoryMb, out string? cudaFailure))
                    {
                        _initialized = true;
                        return true;
                    }

                    if (cudaFailure != null) failures.Add(cudaFailure);
                    if (preference == DevicePreference.Cuda)
                    {
                        throw new InvalidOperationException(
                            $"CUDA was explicitly requested but is not usable: {cudaFailure}. " +
                            "CUDA needs an NVIDIA GPU with a recent driver on x64 Windows or Linux.");
                    }
                }

                // Then Apple Metal (Auto, Mps, Gpu)
                if (preference is DevicePreference.Auto or DevicePreference.Mps or DevicePreference.Gpu)
                {
                    if (TryUseMps(out string? mpsFailure))
                    {
                        _initialized = true;
                        return true;
                    }

                    if (mpsFailure != null) failures.Add(mpsFailure);
                    if (preference == DevicePreference.Mps)
                    {
                        throw new InvalidOperationException(
                            $"Apple Metal (MPS) was explicitly requested but is not usable: {mpsFailure}. " +
                            "Metal needs an Apple silicon Mac.");
                    }
                }

                if (preference == DevicePreference.Gpu)
                {
                    throw new InvalidOperationException(
                        "A GPU was explicitly requested but none is usable (" + string.Join("; ", failures) + "). " +
                        "Supported GPUs: NVIDIA (CUDA) on x64 Windows/Linux, and Apple silicon (Metal) on macOS.");
                }

                SetCpuDevice(failures.Count > 0 ? string.Join("; ", failures) : "no supported GPU found");
                _initialized = true;
                return false;
            }
        }

        private static bool TryUseCuda(DevicePreference preference, int minMemoryMb, out string? failure)
        {
            failure = null;
            if (!IsCudaAvailable)
            {
                failure = "CUDA not available";
                return false;
            }

            long minMemoryBytes = (long)minMemoryMb * 1024 * 1024;
            long totalMemoryBytes = GetCudaTotalMemoryBytes();
            if (totalMemoryBytes > 0 && totalMemoryBytes < minMemoryBytes)
            {
                failure = $"GPU memory below minimum ({totalMemoryBytes / (1024 * 1024)} MB < {minMemoryMb} MB)";
                return false;
            }

            try
            {
                using var testTensor = zeros(10, device: CUDA);
                using var result = testTensor + 1;

                CurrentDevice = CUDA;
                int deviceCount = cuda.device_count();
                GpuMemoryBytes = totalMemoryBytes > 0 ? totalMemoryBytes : 0;
                DeviceDescription = totalMemoryBytes > 0
                    ? $"CUDA GPU (Device 0 of {deviceCount}, {totalMemoryBytes / (1024 * 1024)} MB)"
                    : $"CUDA GPU (Device 0 of {deviceCount})";
                return true;
            }
            catch (Exception ex) when (preference != DevicePreference.Cuda)
            {
                failure = $"CUDA initialization failed: {ex.Message}";
                return false;
            }
        }

        private static bool TryUseMps(out string? failure)
        {
            failure = null;
            if (!IsMpsAvailable)
            {
                failure = System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(
                    System.Runtime.InteropServices.OSPlatform.OSX)
                    ? "Apple Metal not available"
                    : null; // Not a Mac: nothing worth reporting
                return false;
            }

            try
            {
                var mpsDevice = new Device(DeviceType.MPS);
                using var scope = NewDisposeScope();
                using var a = ones(8, 8, device: mpsDevice);
                using var b = a.matmul(a);
                if (b.cpu().sum().item<float>() <= 0f)
                {
                    failure = "Apple Metal self-test returned an unexpected result";
                    return false;
                }

                CurrentDevice = mpsDevice;
                GpuMemoryBytes = 0; // Unified memory: shared with the CPU
                DeviceDescription = "Apple GPU (Metal)";
                return true;
            }
            catch (Exception ex)
            {
                failure = $"Apple Metal initialization failed: {ex.Message}";
                return false;
            }
        }

        private static bool SafeProbe(Func<bool> probe)
        {
            try
            {
                return probe();
            }
            catch
            {
                return false;
            }
        }

        private static void SetCpuDevice(string reason)
        {
            CurrentDevice = CPU;
            DeviceDescription = $"CPU (Reason: {reason})";
            GpuMemoryBytes = 0;
        }

        private static long GetCudaTotalMemoryBytes()
        {
            try
            {
                var startInfo = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = "nvidia-smi",
                    Arguments = "--query-gpu=memory.total --format=csv,noheader,nounits",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using var process = System.Diagnostics.Process.Start(startInfo);
                if (process == null)
                {
                    return 0;
                }

                string output = process.StandardOutput.ReadToEnd();
                process.WaitForExit(2000);

                if (process.ExitCode != 0)
                {
                    return 0;
                }

                string? line = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .FirstOrDefault();

                if (string.IsNullOrWhiteSpace(line))
                {
                    return 0;
                }

                if (long.TryParse(line.Trim(), out long memoryMb))
                {
                    return memoryMb * 1024 * 1024;
                }

                return 0;
            }
            catch
            {
                return 0;
            }
        }

        /// <summary>
        /// Move a tensor to the current device.
        /// </summary>
        public static Tensor ToDevice(Tensor tensor)
        {
            if (!_initialized)
                Initialize();

            return tensor.to(CurrentDevice);
        }

        /// <summary>
        /// Create a tensor on the current device.
        /// </summary>
        public static Tensor CreateTensor(long[] data, ScalarType dtype = ScalarType.Int64)
        {
            if (!_initialized)
                Initialize();

            return tensor(data, dtype: dtype, device: CurrentDevice);
        }

        /// <summary>
        /// Gets the current operating system name.
        /// </summary>
        public static string OperatingSystem =>
            System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(
                System.Runtime.InteropServices.OSPlatform.Windows) ? "Windows" :
            System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(
                System.Runtime.InteropServices.OSPlatform.Linux) ? "Linux" :
            System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(
                System.Runtime.InteropServices.OSPlatform.OSX) ? "macOS" : "Unknown";

        /// <summary>
        /// Gets the process architecture (e.g. "x64", "arm64").
        /// </summary>
        public static string Architecture =>
            System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();

        /// <summary>
        /// Print device information to console.
        /// </summary>
        public static void PrintDeviceInfo()
        {
            if (!_initialized)
                Initialize();

            Console.WriteLine($"Operating System: {OperatingSystem} ({Architecture})");
            Console.WriteLine($"Runtime: {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}");
            Console.WriteLine($"Device: {DeviceDescription}");
            Console.WriteLine($"CUDA Available: {IsCudaAvailable}");
            Console.WriteLine($"Apple Metal Available: {IsMpsAvailable}");

            if (IsCudaAvailable)
            {
                Console.WriteLine($"CUDA Device Count: {cuda.device_count()}");
            }
        }

        /// <summary>
        /// Chooses the device again if the settings differ from the ones in effect. The device is shared by the whole
        /// process, so it can only change while no model is loaded.
        /// </summary>
        /// <param name="preference">Device preference setting.</param>
        /// <param name="minMemoryMb">Minimum dedicated GPU memory required in MB (CUDA only).</param>
        /// <returns>False if a loaded model keeps the current device in use; otherwise true.</returns>
        public static bool TrySwitch(DevicePreference preference, int minMemoryMb = 512)
        {
            lock (_lock)
            {
                if (_initialized && (_preference != preference || _minMemoryMb != minMemoryMb))
                {
                    if (Volatile.Read(ref _loadedModels) > 0)
                    {
                        return false;
                    }

                    Reset();
                }

                Initialize(preference, minMemoryMb);
                return true;
            }
        }

        internal static void ModelLoaded() => Interlocked.Increment(ref _loadedModels);

        internal static void ModelUnloaded() => Interlocked.Decrement(ref _loadedModels);

        /// <summary>
        /// Reset initialization state (primarily for testing).
        /// </summary>
        public static void Reset()
        {
            lock (_lock)
            {
                _initialized = false;
                CurrentDevice = CPU;
                DeviceDescription = "CPU";
                IsCudaAvailable = false;
                IsMpsAvailable = false;
                GpuMemoryBytes = 0;
            }
        }
    }
}
