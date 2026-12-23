namespace Prima.Desktop.Utilities
{
    using System;
    using System.Runtime.InteropServices;

    /// <summary>
    /// Ends the process at once, without the native libraries' exit-time cleanup.
    /// </summary>
    public static class NativeExit
    {
        /// <summary>
        /// Ends the process without running exit-time cleanup on macOS and Linux, where libtorch's cleanup would crash
        /// under a thread that still uses it. Elsewhere, and if that fails, ends it the usual way.
        /// </summary>
        /// <param name="code">The exit code.</param>
        public static void WithoutCleanup(int code)
        {
            if (OperatingSystem.IsMacOS() || OperatingSystem.IsLinux())
            {
                try
                {
                    Exit(code);
                }
                catch (EntryPointNotFoundException)
                {
                }
                catch (DllNotFoundException)
                {
                }
            }

            Environment.Exit(code);
        }

        [DllImport("libc", EntryPoint = "_exit")]
        private static extern void Exit(int code);
    }
}
