namespace Prima.Tui.Text
{
    using System;
    using System.Collections.Generic;
    using System.Text;
    using TUIKit;
    using TUIKit.Content;
    using TUIKit.Unicode;

    /// <summary>
    /// Prepares text for the screen.
    /// </summary>
    public static class SafeText
    {
        /// <summary>
        /// Replaces control characters, so that text from a model or a file cannot send commands to the terminal.
        /// Line breaks are kept and tabs become spaces.
        /// </summary>
        /// <param name="text">The text.</param>
        /// <returns>Text that is safe to draw.</returns>
        public static string Clean(string? text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }

            StringBuilder builder = new StringBuilder(text.Length);
            foreach (char character in text)
            {
                if (character == '\t')
                {
                    builder.Append("    ");
                }
                else if (character == '\n')
                {
                    builder.Append(character);
                }
                else if (character != '\r')
                {
                    builder.Append(char.IsControl(character) ? '\uFFFD' : character);
                }
            }

            return builder.ToString();
        }

        /// <summary>
        /// Cleans text and puts it on one line.
        /// </summary>
        /// <param name="text">The text.</param>
        /// <returns>One line of text.</returns>
        public static string OneLine(string? text)
        {
            return Clean(text).Replace('\n', ' ');
        }

        /// <summary>
        /// Cleans text and breaks it into lines.
        /// </summary>
        /// <param name="text">The text.</param>
        /// <param name="width">The widest line, at least 1.</param>
        /// <returns>The lines.</returns>
        public static IReadOnlyList<string> Wrap(string? text, int width)
        {
            List<string> lines = new List<string>();
            string clean = Clean(text);
            if (clean.Length == 0)
            {
                return lines;
            }

            foreach (string line in clean.Split('\n'))
            {
                if (TextFit.Width(line) <= width)
                {
                    lines.Add(line);
                    continue;
                }

                foreach (StyledText part in TextWrapper.Wrap(StyledText.From(line), Math.Max(1, width)))
                {
                    lines.Add(part.ToPlainString());
                }
            }

            return lines;
        }
    }
}
