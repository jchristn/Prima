using TorchSharp;
using static TorchSharp.torch;

namespace Prima.Core
{
    /// <summary>
    /// Manages GPU/CPU device selection with automatic detection and safe fallback.
    /// </summary>
    public static class DeviceManager
    {
        private static bool _initialized = false;
        private static readonly object _lock = new();

        /// <summary>
        /// Device preference options.
        /// </summary>
        public enum DevicePreference
        {
            /// <summary>Automatically select best available device (GPU preferred).</summary>
            Auto,
            /// <summary>Force CUDA GPU usage (throws if unavailable).</summary>
            Cuda,
            /// <summary>Force CPU usage.</summary>
            Cpu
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
        /// Human-readable description of the current device.
        /// </summary>
        public static string DeviceDescription { get; private set; } = "CPU";

        /// <summary>
        /// GPU memory in bytes (0 if using CPU).
        /// </summary>
        public static long GpuMemoryBytes { get; private set; } = 0;

        /// <summary>
        /// Initialize device management. Safe to call multiple times.
        /// </summary>
        /// <param name="preference">Device preference setting.</param>
        /// <param name="minMemoryMb">Minimum GPU memory required in MB (default 512MB).</param>
        /// <returns>True if GPU is being used, false for CPU.</returns>
        public static bool Initialize(
            DevicePreference preference = DevicePreference.Auto,
            int minMemoryMb = 512)
        {
            lock (_lock)
            {
                if (_initialized)
                    return CurrentDevice.type == DeviceType.CUDA;

                // Check for environment variable override
                var forceCpu = Environment.GetEnvironmentVariable("FORCE_CPU");
                if (forceCpu == "true" || forceCpu == "1")
                {
                    SetCpuDevice("Forced by FORCE_CPU environment variable");
                    _initialized = true;
                    return false;
                }

                // Probe CUDA availability
                IsCudaAvailable = cuda.is_available();

                if (preference == DevicePreference.Cpu)
                {
                    SetCpuDevice("User requested CPU");
                    _initialized = true;
                    return false;
                }

                if (!IsCudaAvailable)
                {
                    if (preference == DevicePreference.Cuda)
                    {
                        throw new InvalidOperationException(
                            "CUDA was explicitly requested but is not available. " +
                            "Ensure NVIDIA drivers and CUDA toolkit are installed.");
                    }
                    SetCpuDevice("CUDA not available");
                    _initialized = true;
                    return false;
                }

                // CUDA is available - verify it works
                try
                {
                    // Test tensor creation on GPU
                    using var testTensor = zeros(10, device: CUDA);
                    using var result = testTensor + 1;

                    // GPU is good to use
                    CurrentDevice = CUDA;
                    int deviceCount = cuda.device_count();
                    DeviceDescription = $"CUDA GPU (Device 0 of {deviceCount})";
                    _initialized = true;
                    return true;
                }
                catch (Exception ex) when (preference == DevicePreference.Auto)
                {
                    SetCpuDevice($"GPU initialization failed: {ex.Message}");
                    _initialized = true;
                    return false;
                }
            }
        }

        private static void SetCpuDevice(string reason)
        {
            CurrentDevice = CPU;
            DeviceDescription = $"CPU (Reason: {reason})";
            GpuMemoryBytes = 0;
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
        /// Print device information to console.
        /// </summary>
        public static void PrintDeviceInfo()
        {
            if (!_initialized)
                Initialize();

            Console.WriteLine($"Operating System: {OperatingSystem}");
            Console.WriteLine($"Runtime: {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}");
            Console.WriteLine($"Device: {DeviceDescription}");
            Console.WriteLine($"CUDA Available: {IsCudaAvailable}");

            if (IsCudaAvailable)
            {
                Console.WriteLine($"CUDA Device Count: {cuda.device_count()}");
            }
            else
            {
                Console.WriteLine("CUDA Backend: " + (OperatingSystem switch
                {
                    "Windows" => "TorchSharp-cuda-windows (if installed)",
                    "Linux" => "TorchSharp-cuda-linux (if installed)",
                    "macOS" => "Not available (CUDA not supported on macOS)",
                    _ => "Unknown"
                }));
            }
        }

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
                GpuMemoryBytes = 0;
            }
        }
    }
}
