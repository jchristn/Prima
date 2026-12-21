using System;
using System.Diagnostics;

namespace Prima.Workbench.Utilities;

/// <summary>
/// The project's web addresses, and opening them in the browser.
/// </summary>
public static class WebLinks
{
    /// <summary>The source repository.</summary>
    public const string Repository = "https://github.com/jchristn/prima";

    /// <summary>The license text.</summary>
    public const string License = "https://github.com/jchristn/prima/blob/main/LICENSE.md";

    /// <summary>The community Discord server.</summary>
    public const string Discord = "https://discord.gg/tRAN8HgvK5";

    /// <summary>
    /// Opens an address in the default browser.
    /// </summary>
    public static void Open(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppLog.Problem($"Could not open {url}", ex);
        }
    }
}
