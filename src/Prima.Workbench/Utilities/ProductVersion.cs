namespace Prima.Workbench.Utilities
{
    using System;

    /// <summary>
    /// The version of Prima, as set in src/Directory.Build.props.
    /// </summary>
    public static class ProductVersion
    {
        /// <summary>
        /// The version as shown to people, for example "v1.2.3".
        /// </summary>
        public static string Display
        {
            get
            {
                Version? version = typeof(ProductVersion).Assembly.GetName().Version;
                return version == null ? "unknown" : "v" + version.ToString(3);
            }
        }
    }
}
