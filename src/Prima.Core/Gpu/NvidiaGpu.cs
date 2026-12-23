namespace Prima.Core.Gpu
{
    using System;
    using System.ComponentModel;
    using System.Diagnostics;

    /// <summary>
    /// The first NVIDIA GPU nvidia-smi reports, found without loading libtorch.
    /// </summary>
    public sealed class NvidiaGpu
    {
        private NvidiaGpu(string name, string driverVersion)
        {
            Name = name;
            DriverVersion = driverVersion;
        }

        /// <summary>The GPU's name, such as NVIDIA GeForce RTX 4070.</summary>
        public string Name { get; }

        /// <summary>The NVIDIA driver version, such as 572.16.</summary>
        public string DriverVersion { get; }

        /// <summary>
        /// Asks nvidia-smi, which comes with the NVIDIA driver, for the first GPU.
        /// </summary>
        /// <returns>The GPU, or null when there is no NVIDIA driver or GPU.</returns>
        public static NvidiaGpu? Detect()
        {
            ProcessStartInfo start = new ProcessStartInfo("nvidia-smi")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            start.ArgumentList.Add("--query-gpu=name,driver_version");
            start.ArgumentList.Add("--format=csv,noheader");
            try
            {
                using (Process? process = Process.Start(start))
                {
                    if (process == null) return null;
                    string output = process.StandardOutput.ReadToEnd();
                    if (!process.WaitForExit(5000))
                    {
                        process.Kill(true);
                        return null;
                    }

                    if (process.ExitCode != 0) return null;
                    foreach (string line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        string[] parts = line.Split(',', StringSplitOptions.TrimEntries);
                        if (parts.Length >= 2 && parts[0].Length > 0) return new NvidiaGpu(parts[0], parts[1]);
                    }

                    return null;
                }
            }
            catch (Win32Exception)
            {
                return null;
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }
    }
}
