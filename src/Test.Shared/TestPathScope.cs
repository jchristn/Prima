namespace Test.Shared
{
    using System;
    using System.IO;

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

            if (Directory.Exists(PathValue))
            {
                Directory.Delete(PathValue, recursive: true);
            }
        }
    }
}
