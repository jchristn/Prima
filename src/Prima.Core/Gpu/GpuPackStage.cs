namespace Prima.Core.Gpu
{
    /// <summary>
    /// The steps of installing a GPU support pack.
    /// </summary>
    public enum GpuPackStage
    {
        /// <summary>Checking free disk space.</summary>
        Checking,

        /// <summary>Downloading the archive.</summary>
        Downloading,

        /// <summary>Checking the archive's SHA-256.</summary>
        Verifying,

        /// <summary>Extracting the libraries.</summary>
        Extracting,

        /// <summary>Installed.</summary>
        Done
    }
}
