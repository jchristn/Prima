namespace Prima.Tui.Pages
{
    /// <summary>
    /// What a piece of text means, which decides its color.
    /// </summary>
    public enum Tone
    {
        /// <summary>Ordinary text.</summary>
        Normal,

        /// <summary>Less important text.</summary>
        Muted,

        /// <summary>Highlighted text.</summary>
        Accent,

        /// <summary>Something went well.</summary>
        Success,

        /// <summary>Something needs attention.</summary>
        Warning,

        /// <summary>Something went wrong.</summary>
        Error
    }
}
