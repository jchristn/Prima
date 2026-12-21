namespace Prima.Tui.Dialogs
{
    /// <summary>
    /// What a <see cref="PathDialog"/> asks for.
    /// </summary>
    public enum PathMode
    {
        /// <summary>A folder, which may be new.</summary>
        Folder,

        /// <summary>One existing file.</summary>
        OpenFile,

        /// <summary>One or more existing files.</summary>
        OpenFiles,

        /// <summary>A file to write.</summary>
        SaveFile
    }
}
