namespace Test.Shared
{
    using System;
    using System.IO;
    using System.Threading;

    internal sealed class TestPathScope : IDisposable
    {
        private bool _Disposed;

        internal TestPathScope(string prefix)
        {
            PathValue = Path.Combine(
                Path.GetTempPath(),
                prefix + "_" + Guid.NewGuid().ToString("N"));

            Directory.CreateDirectory(PathValue);
        }

        internal string PathValue { get; }

        public void Dispose()
        {
            if (_Disposed)
            {
                return;
            }

            _Disposed = true;

            // Windows does not delete files that are open, and the app may still be finishing a check in the background.
            for (int attempt = 1; Directory.Exists(PathValue); attempt++)
            {
                try
                {
                    Directory.Delete(PathValue, recursive: true);
                    return;
                }
                catch (Exception ex) when (OperatingSystem.IsWindows() && attempt < 20 && (ex is IOException or UnauthorizedAccessException))
                {
                    Thread.Sleep(100);
                }
            }
        }
    }
}
