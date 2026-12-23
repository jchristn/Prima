namespace Prima.Core.Gpu
{
    using System;
    using System.IO;
    using System.Runtime.InteropServices;

    /// <summary>
    /// The operating system calls GPU support needs.
    /// </summary>
    internal static class NativeMethods
    {
        /// <summary>
        /// Tells whether libtorch is already loaded in this process, which means it is too late to use a pack.
        /// </summary>
        /// <returns>True when torch_cpu is loaded.</returns>
        internal static bool IsLibtorchLoaded()
        {
            if (OperatingSystem.IsWindows())
            {
                return GetModuleHandleW("torch_cpu.dll") != IntPtr.Zero;
            }

            if (OperatingSystem.IsLinux())
            {
                try
                {
                    return File.ReadAllText("/proc/self/maps").Contains("libtorch_cpu.so", StringComparison.Ordinal);
                }
                catch (IOException)
                {
                    return false;
                }
                catch (UnauthorizedAccessException)
                {
                    return false;
                }
            }

            return false;
        }

        /// <summary>
        /// Finds the file libtorch's CPU library was loaded from.
        /// </summary>
        /// <returns>The full path, or null when it is not loaded or this system cannot tell.</returns>
        internal static string? LoadedLibtorchPath()
        {
            if (OperatingSystem.IsWindows())
            {
                IntPtr module = GetModuleHandleW("torch_cpu.dll");
                if (module == IntPtr.Zero) return null;
                char[] buffer = new char[32768];
                int length = GetModuleFileNameW(module, buffer, buffer.Length);
                return length > 0 ? new string(buffer, 0, length) : null;
            }

            if (OperatingSystem.IsLinux())
            {
                try
                {
                    foreach (string line in File.ReadLines("/proc/self/maps"))
                    {
                        int slash = line.IndexOf('/', StringComparison.Ordinal);
                        if (slash >= 0 && line.EndsWith("/libtorch_cpu.so", StringComparison.Ordinal)) return line.Substring(slash);
                    }
                }
                catch (IOException)
                {
                    return null;
                }
                catch (UnauthorizedAccessException)
                {
                    return null;
                }
            }

            return null;
        }

        /// <summary>
        /// Adds a folder to the places Windows looks for a library loaded by name.
        /// </summary>
        /// <param name="folder">The folder.</param>
        internal static void AddWindowsSearchFolder(string folder)
        {
            if (OperatingSystem.IsWindows())
            {
                SetDllDirectoryW(folder);
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern IntPtr GetModuleHandleW(string moduleName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern int GetModuleFileNameW(IntPtr module, [Out] char[] fileName, int size);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetDllDirectoryW(string pathName);
    }
}
