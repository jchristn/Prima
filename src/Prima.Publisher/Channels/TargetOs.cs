namespace Prima.Publisher.Channels
{
    using System;
    using System.Collections.Generic;
    using Prima.Publisher.Manifest;

    /// <summary>The operating system a channel's native packaging must run on.</summary>
    public enum TargetOs
    {
        /// <summary>Runs on any OS (.NET cross-compiles; no native packager needed).</summary>
        Any,

        /// <summary>Requires Windows (signtool, Inno Setup, WiX).</summary>
        Windows,

        /// <summary>Requires macOS (codesign, notarytool, hdiutil).</summary>
        MacOs,

        /// <summary>Requires Linux (fpm, appimagetool, createrepo, dpkg).</summary>
        Linux
    }
}
