using Prima.Core;
using Prima.Workbench.Models;
using System;

namespace Prima.Workbench.Services;

/// <summary>
/// Turns the Compute device settings (and the Training screen's Device picker) into the device Prima.Core uses.
/// </summary>
public static class ComputeDevice
{
    /// <summary>
    /// Chooses the device for a job. "Always use the CPU" wins, then an explicit choice on the screen, then the
    /// preferred device from Settings. "GPU" means a GPU is required; "Auto" falls back to the CPU.
    /// </summary>
    /// <param name="settings">The app settings, or null for defaults.</param>
    /// <param name="requested">"GPU" or "CPU" to override the preferred device; null or "Auto" uses it.</param>
    public static DeviceManager.DevicePreference Choose(AppSettings? settings, string? requested = null)
    {
        if (settings?.ForceCpu == true)
        {
            return DeviceManager.DevicePreference.Cpu;
        }

        var choice = string.IsNullOrEmpty(requested) || requested.Equals("Auto", StringComparison.OrdinalIgnoreCase)
            ? settings?.DefaultDevice
            : requested;

        return choice?.ToUpperInvariant() switch
        {
            "CPU" => DeviceManager.DevicePreference.Cpu,
            "GPU" or "CUDA" => DeviceManager.DevicePreference.Gpu,
            _ => DeviceManager.DevicePreference.Auto,
        };
    }

    /// <summary>
    /// Applies the chosen device to a model configuration and, when no model is loaded, to the process.
    /// </summary>
    /// <returns>False if another loaded model keeps the previous device in use.</returns>
    public static bool Apply(ModelConfiguration configuration, AppSettings? settings, string? requested = null)
    {
        configuration.DevicePreference = Choose(settings, requested);
        configuration.MinimumGpuMemoryMb = settings?.MinimumGpuMemoryMb ?? new AppSettings().MinimumGpuMemoryMb;
        return DeviceManager.TrySwitch(configuration.DevicePreference, configuration.MinimumGpuMemoryMb);
    }
}
