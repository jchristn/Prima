namespace Prima.Tui.Dialogs
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using Prima.Tui.Pages;
    using Prima.Tui.Text;
    using TUIKit;
    using TUIKit.Input;
    using TUIKit.Unicode;
    using TUIKit.Widgets;

    /// <summary>
    /// Picks files and folders. The path can be typed or pasted, and the list below shows what is there. The result is a
    /// list of full paths, or null when it was cancelled.
    /// </summary>
    public sealed class PathDialog : PrimaDialog
    {
        private readonly PathMode _Mode;
        private readonly IReadOnlyList<string> _Extensions;
        private readonly TextField _Field = new TextField();
        private readonly List<string> _Marked = new List<string>();
        private List<PathEntry> _Entries = new List<PathEntry>();
        private string? _Problem;
        private string? _ListedPath;
        private IReadOnlyList<string>? _ListedFolders;
        private IReadOnlyList<string>? _ListedFiles;
        private int _Current;
        private int _Top;
        private int _Height = 1;

        /// <summary>
        /// Initializes a new instance of the <see cref="PathDialog"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="title">The title.</param>
        /// <param name="mode">What to ask for.</param>
        /// <param name="folder">The folder to start in. A missing folder starts in the home folder.</param>
        /// <param name="fileName">The suggested file name. Empty for none.</param>
        /// <param name="extensions">Extensions with their dot that are shown. Empty shows every file.</param>
        public PathDialog(UiContext ui, string title, PathMode mode, string? folder, string fileName, IReadOnlyList<string> extensions)
            : base(ui, title)
        {
            ArgumentNullException.ThrowIfNull(fileName);
            ArgumentNullException.ThrowIfNull(extensions);
            _Mode = mode;
            _Extensions = extensions;
            MinContentWidth = 60;
            MinContentHeight = 12;
            MaxContentHeight = 18;
            _Field.ApplyTheme(Ui.Theme);
            _Field.OnFocusChanged(true);
            _Field.IsFocused = true;
            FooterHint = Ui.Text[mode == PathMode.OpenFiles ? "dialog.path.hint.files" : "dialog.path.hint"];
            string start = !string.IsNullOrEmpty(folder) && Directory.Exists(folder) ? folder : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            SetPath(WithSeparator(Path.GetFullPath(start)) + fileName);
        }

        /// <summary>
        /// The path as typed.
        /// </summary>
        public string TypedPath
        {
            get { return _Field.Value; }
        }

        /// <summary>
        /// The lines of the list.
        /// </summary>
        public IReadOnlyList<PathEntry> Entries
        {
            get { return _Entries; }
        }

        /// <summary>
        /// Splits file dialog filters such as "Models|*.bin;*.gguf" or ".txt" into extensions.
        /// </summary>
        /// <param name="filters">The filters.</param>
        /// <returns>Extensions with their dot. Empty means every file.</returns>
        public static IReadOnlyList<string> ParseFilters(IEnumerable<string>? filters)
        {
            List<string> extensions = new List<string>();
            foreach (string filter in filters ?? Array.Empty<string>())
            {
                string patterns = filter.Contains('|', StringComparison.Ordinal) ? filter.Substring(filter.LastIndexOf('|') + 1) : filter;
                foreach (string pattern in patterns.Split(new char[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    string extension = pattern.TrimStart('*');
                    if (extension.Length < 2 || extension == ".*")
                    {
                        continue;
                    }

                    extension = extension.StartsWith('.') ? extension : "." + extension;
                    if (!extensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
                    {
                        extensions.Add(extension);
                    }
                }
            }

            return extensions;
        }

        /// <summary>
        /// Finds the start of a new full path typed behind a folder: "/" or "~", or on Windows a drive such as "C:" or "~".
        /// </summary>
        /// <param name="typed">The text in the field.</param>
        /// <param name="windows">Whether Windows paths apply.</param>
        /// <returns>The new path so far, or null if the text goes on with the old one.</returns>
        public static string? FindNewStart(string typed, bool windows)
        {
            ArgumentNullException.ThrowIfNull(typed);
            int length = windows && typed.EndsWith(':') ? 2 : 1;
            if (typed.Length < length + 2)
            {
                return null;
            }

            string start = typed.Substring(typed.Length - length);
            char before = typed[typed.Length - length - 1];
            bool behindFolder = before == '/' || (windows && before == '\\');
            bool begins = start == "~" || (windows ? length == 2 && char.IsAsciiLetter(start[0]) : start == "/");
            return behindFolder && begins ? start : null;
        }

        /// <inheritdoc/>
        public override bool HandlePaste(string text)
        {
            ArgumentNullException.ThrowIfNull(text);

            // Terminals paste a dropped file as its path, sometimes quoted or with escaped spaces.
            string path = SafeText.OneLine(text).Trim().Trim('"', '\'').Trim();
            if (!OperatingSystem.IsWindows())
            {
                path = path.Replace("\\ ", " ", StringComparison.Ordinal);
            }

            if (Path.IsPathRooted(path) || path.StartsWith('~'))
            {
                SetPath(path);
            }
            else
            {
                _Field.HandlePaste(path);
                Refresh();
            }

            return true;
        }

        /// <inheritdoc/>
        protected override int MeasureContentWidth(int availableWidth)
        {
            return Math.Min(availableWidth, 76);
        }

        /// <inheritdoc/>
        protected override int MeasureContentHeight(int contentWidth)
        {
            return MaxContentHeight;
        }

        /// <inheritdoc/>
        protected override void RenderContent(ISurface content)
        {
            ArgumentNullException.ThrowIfNull(content);
            int width = content.Size.Width;
            Rect area = new Rect(0, 0, width, 1);
            _Field.NormalStyle = Ui.Style(Tone.Normal).WithAttribute(CellAttributes.Underline, true);
            _Field.Render(new ClipSurface(content, area, area));

            string types = _Mode == PathMode.Folder ? string.Empty : _Extensions.Count == 0 ? Ui.Text["dialog.path.any"] : string.Join(" ", _Extensions);
            content.DrawText(0, 1, TextFit.Ellipsize(_Problem ?? types, width), Ui.Style(_Problem == null ? Tone.Muted : Tone.Error));

            _Height = Math.Max(1, content.Size.Height - 3);
            _Current = Math.Clamp(_Current, 0, Math.Max(0, _Entries.Count - 1));
            _Top = Math.Clamp(_Top, Math.Max(0, _Current - _Height + 1), _Current);
            for (int i = 0; i < _Height && _Top + i < _Entries.Count; i++)
            {
                PathEntry entry = _Entries[_Top + i];
                bool selected = _Top + i == _Current;
                CellStyle style = selected ? Ui.Theme.Selection : Ui.Style(entry.Accept && !_Marked.Contains(entry.Path) && !File.Exists(entry.Path) ? Tone.Accent : Tone.Normal);
                if (selected)
                {
                    content.Fill(new Rect(0, i + 3, width, 1), Cell.Blank(style));
                }

                string mark = _Marked.Contains(entry.Path) ? Ui.Glyph("✓", "x") : " ";
                content.DrawText(0, i + 3, mark, style);
                content.DrawText(2, i + 3, TextFit.Ellipsize(SafeText.OneLine(entry.Label), width - 3), style);
            }

            if (_Entries.Count == 0 && _Problem == null)
            {
                content.DrawText(2, 3, Ui.Text["dialog.path.empty"], Ui.Style(Tone.Muted));
            }

            if (_Top + _Height < _Entries.Count)
            {
                content.DrawText(width - 1, content.Size.Height - 1, Ui.Glyph("↓", "v"), Ui.Style(Tone.Accent));
            }
        }

        /// <inheritdoc/>
        protected override void OnKey(KeyEvent key)
        {
            switch (key.Code)
            {
                case KeyCode.Escape:
                    Close(null);
                    break;
                case KeyCode.Enter:
                    Choose();
                    break;
                case KeyCode.Up:
                    _Current = Math.Max(0, _Current - 1);
                    break;
                case KeyCode.Down:
                    _Current = Math.Min(Math.Max(0, _Entries.Count - 1), _Current + 1);
                    break;
                case KeyCode.PageUp:
                    _Current = Math.Max(0, _Current - _Height);
                    break;
                case KeyCode.PageDown:
                    _Current = Math.Min(Math.Max(0, _Entries.Count - 1), _Current + _Height);
                    break;
                case KeyCode.Tab:
                    Mark();
                    break;
                default:
                    string before = _Field.Value;
                    _Field.HandleKey(key);
                    StartOver(key);
                    if (!string.Equals(before, _Field.Value, StringComparison.Ordinal))
                    {
                        Refresh();
                    }

                    break;
            }
        }

        /// <inheritdoc/>
        protected override void OnMouse(MouseEvent mouse)
        {
            ArgumentNullException.ThrowIfNull(mouse);
            if (mouse.Kind == MouseEventKind.Wheel)
            {
                _Current = Math.Clamp(_Current + (mouse.Button == MouseButton.WheelUp ? -1 : 1), 0, Math.Max(0, _Entries.Count - 1));
                return;
            }

            int index = _Top + mouse.Y - 3;
            if (mouse.Kind == MouseEventKind.Press && mouse.Button == MouseButton.Left && mouse.Y >= 3 && index < _Entries.Count)
            {
                _Current = index;
                Choose();
            }
        }

        private static string WithSeparator(string path)
        {
            return Path.EndsInDirectorySeparator(path) ? path : path + Path.DirectorySeparatorChar;
        }

        private static string Expand(string path)
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (path == "~")
            {
                return WithSeparator(home);
            }

            return path.StartsWith("~/", StringComparison.Ordinal) || path.StartsWith("~\\", StringComparison.Ordinal) ? Path.Combine(home, path.Substring(2)) : path;
        }

        // The path is filled in to begin with. Typing the start of a full path behind it means a new path from the top.
        private void StartOver(KeyEvent key)
        {
            string? start = key.Code == KeyCode.Character ? FindNewStart(_Field.Value, OperatingSystem.IsWindows()) : null;
            if (start != null)
            {
                _Field.Value = start;
            }
        }

        private void SetPath(string path)
        {
            _Field.Value = path;
            Refresh();
        }

        private void Mark()
        {
            PathEntry? entry = _Entries.ElementAtOrDefault(_Current);
            if (entry == null)
            {
                return;
            }

            if (_Mode == PathMode.OpenFiles && entry.Accept && File.Exists(entry.Path))
            {
                string path = entry.Path;
                if (!_Marked.Remove(path))
                {
                    _Marked.Add(path);
                }

                int before = _Entries.Count;
                Refresh();
                _Current = Math.Clamp(_Entries.FindIndex(candidate => candidate.Path == path && !candidate.IsFolder) + (_Entries.Count >= before ? 1 : 0), 0, _Entries.Count - 1);
            }
            else if (entry.IsFolder)
            {
                SetPath(WithSeparator(entry.Path));
            }
            else if (entry.Path.Length > 0)
            {
                SetPath(entry.Path);
            }
        }

        private void Choose()
        {
            PathEntry? entry = _Entries.ElementAtOrDefault(_Current);
            if (entry == null)
            {
                return;
            }

            if (entry.IsFolder)
            {
                string name = _Mode == PathMode.SaveFile ? Path.GetFileName(_Field.Value) : string.Empty;
                string target = WithSeparator(entry.Path);

                // While saving, a typed name that only narrowed the list to this folder is not a file name to keep.
                bool keep = name.Length > 0 && !Path.GetFileName(Path.TrimEndingDirectorySeparator(entry.Path)).StartsWith(name, StringComparison.OrdinalIgnoreCase);
                SetPath(keep ? target + name : target);
                _Current = 0;
                return;
            }

            if (entry.Accept)
            {
                Close(entry.Path.Length == 0 ? _Marked.ToArray() : new string[] { entry.Path });
            }
        }

        private void Refresh()
        {
            _Current = 0;
            _Top = 0;
            _Problem = null;
            _Entries = new List<PathEntry>();
            try
            {
                string full = Expand(_Field.Value.Trim());
                if (full.Length == 0 || !Path.IsPathRooted(full))
                {
                    _Problem = Ui.Text["dialog.path.full"];
                    return;
                }

                string folder = Path.EndsInDirectorySeparator(full) ? full : Path.GetDirectoryName(full) ?? full;
                string name = Path.EndsInDirectorySeparator(full) ? string.Empty : Path.GetFileName(full);
                AddAcceptEntries(full, folder, name);
                if (!Directory.Exists(folder))
                {
                    if (_Entries.Count == 0)
                    {
                        _Problem = Ui.Text["dialog.path.missing"];
                    }

                    return;
                }

                string? parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)));
                if (name.Length == 0 && parent != null)
                {
                    _Entries.Add(new PathEntry(".." + Path.DirectorySeparatorChar, parent, true, false));
                }

                AddFolderContents(folder, _Mode == PathMode.SaveFile ? string.Empty : name);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                _Problem = ex.Message;
            }
        }

        private void AddAcceptEntries(string full, string folder, string name)
        {
            switch (_Mode)
            {
                case PathMode.Folder:
                    string target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(full));
                    bool exists = Directory.Exists(target);
                    bool partial = !exists && name.Length > 0 && Directory.Exists(folder)
                        && ListFolders(folder).Any(path => Path.GetFileName(path).StartsWith(name, StringComparison.OrdinalIgnoreCase));
                    if (exists)
                    {
                        _Entries.Add(new PathEntry(Ui.Text.Format("dialog.path.use", target), target, false, true));
                    }
                    else if (!partial && Directory.Exists(folder))
                    {
                        _Entries.Add(new PathEntry(Ui.Text.Format("dialog.path.create", target), target, false, true));
                    }

                    break;
                case PathMode.SaveFile when name.Length > 0 && !Directory.Exists(full):
                    string file = Path.GetFullPath(full);
                    if (Path.GetExtension(file).Length == 0 && _Extensions.Count > 0)
                    {
                        file += _Extensions[0];
                    }

                    _Entries.Add(new PathEntry(Ui.Text.Format("dialog.path.save", Path.GetFileName(file)), file, false, true));
                    break;
                case PathMode.OpenFiles when _Marked.Count > 0:
                    _Entries.Add(new PathEntry(Ui.Text.Format("dialog.path.marked", _Marked.Count), string.Empty, false, true));
                    break;
                default:
                    break;
            }
        }

        // Typing filters the same folder again and again, so a folder is read once while the user stays in it.
        private IReadOnlyList<string> ListFolders(string folder)
        {
            if (_ListedFolders == null || !string.Equals(_ListedPath, folder, StringComparison.Ordinal))
            {
                _ListedFiles = null;
                _ListedFolders = Directory.EnumerateDirectories(folder).OrderBy(path => path, StringComparer.CurrentCultureIgnoreCase).ToList();
                _ListedPath = folder;
            }

            return _ListedFolders;
        }

        private IReadOnlyList<string> ListFiles(string folder)
        {
            ListFolders(folder);
            _ListedFiles ??= Directory.EnumerateFiles(folder).OrderBy(path => path, StringComparer.CurrentCultureIgnoreCase).ToList();
            return _ListedFiles;
        }

        private void AddFolderContents(string folder, string prefix)
        {
            bool hidden = prefix.StartsWith('.');
            bool Shown(string path)
            {
                string name = Path.GetFileName(path);
                return (hidden || !name.StartsWith('.')) && name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
            }

            foreach (string path in ListFolders(folder).Where(Shown))
            {
                _Entries.Add(new PathEntry(Path.GetFileName(path) + Path.DirectorySeparatorChar, path, true, false));
            }

            if (_Mode == PathMode.Folder)
            {
                return;
            }

            foreach (string path in ListFiles(folder).Where(Shown))
            {
                bool typed = string.Equals(Path.GetFileName(path), prefix, StringComparison.Ordinal);
                if (typed || _Extensions.Count == 0 || _Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                {
                    _Entries.Add(new PathEntry(Path.GetFileName(path), path, false, true));
                }
            }
        }
    }
}
