namespace Prima.Tui.Shell
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using Prima.Tui.Pages;
    using Prima.Workbench.Utilities;
    using TUIKit;
    using TUIKit.Input;
    using TUIKit.Unicode;

    /// <summary>
    /// The start screen: logo, name, tagline, links and copyright.
    /// </summary>
    public sealed class SplashView
    {
        private readonly UiContext _Ui;
        private readonly IReadOnlyList<string> _Logo;
        private Rect _Source = Rect.Empty;
        private Rect _Chat = Rect.Empty;

        /// <summary>
        /// Initializes a new instance of the <see cref="SplashView"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        public SplashView(UiContext ui)
        {
            ArgumentNullException.ThrowIfNull(ui);
            _Ui = ui;
            _Logo = ReadLogo(ui.Ascii);
        }

        /// <summary>
        /// True while Prima is still loading, which the screen says.
        /// </summary>
        public bool Loading { get; set; } = true;

        /// <summary>
        /// Reads the logo.
        /// </summary>
        /// <param name="ascii">True for the version with plain characters.</param>
        /// <returns>The lines.</returns>
        public static IReadOnlyList<string> ReadLogo(bool ascii)
        {
            string name = ascii ? "Prima.Tui.Assets.logo-ascii.txt" : "Prima.Tui.Assets.logo.txt";
            using (Stream stream = typeof(SplashView).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException("The logo is missing from the build."))
            using (StreamReader reader = new StreamReader(stream))
            {
                return reader.ReadToEnd().TrimEnd().Split('\n').Select(line => line.TrimEnd('\r')).ToList();
            }
        }

        /// <summary>
        /// Opens a link when the mouse is on it.
        /// </summary>
        /// <param name="mouse">The event.</param>
        /// <returns>True when a link was opened.</returns>
        public bool HandleMouse(MouseEvent mouse)
        {
            ArgumentNullException.ThrowIfNull(mouse);
            if (mouse.Kind != MouseEventKind.Press)
            {
                return false;
            }

            Point point = new Point(mouse.X, mouse.Y);
            if (_Source.Contains(point))
            {
                WebLinks.Open(WebLinks.Repository);
                return true;
            }

            if (_Chat.Contains(point))
            {
                WebLinks.Open(WebLinks.Discord);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Draws the start screen.
        /// </summary>
        /// <param name="surface">The whole terminal.</param>
        public void Render(ISurface surface)
        {
            ArgumentNullException.ThrowIfNull(surface);
            int width = surface.Size.Width;
            int height = surface.Size.Height;
            bool roomy = height >= _Logo.Count + 10;
            int content = _Logo.Count + (roomy ? 9 : 7);
            bool logo = height >= content;
            int y = Math.Max(0, (height - (logo ? content : content - _Logo.Count)) / 2);

            if (logo)
            {
                int left = (width - _Logo.Max(line => line.Length)) / 2;
                foreach (string line in _Logo)
                {
                    surface.DrawText(Math.Max(0, left), y++, line, _Ui.Style(Tone.Accent));
                }

                y++;
            }

            Center(surface, y++, "p r i m a", _Ui.Bold(Tone.Normal));
            Center(surface, y++, _Ui.Text["splash.tagline"], _Ui.Style(Tone.Normal));
            y += roomy ? 1 : 0;

            string source = _Ui.Text["splash.source"];
            string chat = _Ui.Text["splash.chat"];
            const int gap = 4;
            int x = Math.Max(0, (width - TextFit.Width(source) - TextFit.Width(chat) - gap) / 2);
            _Source = Link(surface, x, y, source, WebLinks.Repository);
            _Chat = Link(surface, x + TextFit.Width(source) + gap, y, chat, WebLinks.Discord);
            y++;
            Center(surface, y++, "(c)2026 Joel Christner", _Ui.Style(Tone.Muted));
            y += roomy ? 1 : 0;
            Center(surface, y, _Ui.Text[Loading ? "splash.loading" : "splash.continue"], _Ui.Style(Tone.Muted));
        }

        private static void Center(ISurface surface, int y, string text, CellStyle style)
        {
            surface.DrawText(Math.Max(0, (surface.Size.Width - TextFit.Width(text)) / 2), y, text, style);
        }

        private Rect Link(ISurface surface, int x, int y, string text, string address)
        {
            CellStyle style = _Ui.Style(Tone.Accent).WithAttribute(CellAttributes.Underline, true).WithHyperlink(new Uri(address));
            return new Rect(x, y, surface.DrawText(x, y, text, style), 1);
        }
    }
}
