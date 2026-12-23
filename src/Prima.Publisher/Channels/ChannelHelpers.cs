namespace Prima.Publisher.Channels
{
    using System;
    using System.Collections.Generic;
    using Prima.Publisher.Manifest;

    /// <summary>
    /// Shared helpers for driver implementations: RID classification, naming, and small text utilities.
    /// </summary>
    public static class ChannelHelpers
    {
        /// <summary>
        /// Determines which OS a runtime identifier targets.
        /// </summary>
        /// <param name="rid">The runtime identifier (win-x64, osx-arm64, linux-x64, ...).</param>
        /// <returns>The OS family of the RID.</returns>
        public static TargetOs OsForRid(string rid)
        {
            if (string.IsNullOrEmpty(rid)) return TargetOs.Any;
            if (rid.StartsWith("win", StringComparison.OrdinalIgnoreCase)) return TargetOs.Windows;
            if (rid.StartsWith("osx", StringComparison.OrdinalIgnoreCase)) return TargetOs.MacOs;
            if (rid.StartsWith("linux", StringComparison.OrdinalIgnoreCase)) return TargetOs.Linux;
            return TargetOs.Any;
        }

        /// <summary>
        /// Maps a RID to the Debian/AppImage architecture token (amd64, arm64).
        /// </summary>
        /// <param name="rid">The runtime identifier.</param>
        /// <returns>The dpkg-style architecture.</returns>
        public static string DebArch(string rid)
        {
            if (rid.EndsWith("arm64", StringComparison.OrdinalIgnoreCase)) return "arm64";
            if (rid.EndsWith("x64", StringComparison.OrdinalIgnoreCase)) return "amd64";
            return "amd64";
        }

        /// <summary>
        /// Maps a RID to the RPM architecture token (x86_64, aarch64).
        /// </summary>
        /// <param name="rid">The runtime identifier.</param>
        /// <returns>The rpm-style architecture.</returns>
        public static string RpmArch(string rid)
        {
            if (rid.EndsWith("arm64", StringComparison.OrdinalIgnoreCase)) return "aarch64";
            if (rid.EndsWith("x64", StringComparison.OrdinalIgnoreCase)) return "x86_64";
            return "x86_64";
        }

        /// <summary>
        /// Resolves the applicable runtimes for a channel: its own subset when set, otherwise every
        /// build runtime, further narrowed to those matching the channel's required OS.
        /// </summary>
        /// <param name="manifest">The manifest (for the build runtime matrix).</param>
        /// <param name="config">The channel configuration.</param>
        /// <param name="requiredOs">The channel's required OS (<see cref="TargetOs.Any"/> keeps all).</param>
        /// <returns>The resolved, filtered runtime list.</returns>
        public static List<string> ResolveRuntimes(PublisherManifest manifest, ChannelConfig config, TargetOs requiredOs)
        {
            List<string> source = (config.Runtimes != null && config.Runtimes.Count > 0)
                ? config.Runtimes
                : manifest.Build.Runtimes;

            List<string> result = new List<string>();
            foreach (string rid in source)
            {
                if (requiredOs == TargetOs.Any || OsForRid(rid) == requiredOs)
                {
                    result.Add(rid);
                }
            }

            return result;
        }
    }
}
