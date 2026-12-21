namespace Prima.Tui.Text
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using System.Reflection;
    using System.Text;
    using System.Text.Json;

    /// <summary>
    /// The text catalog. Every string the terminal app owns is looked up here by key, in the chosen language, then its
    /// parent language, then English.
    /// </summary>
    public class Localizer
    {
        /// <summary>
        /// The language every string exists in.
        /// </summary>
        public const string SourceLocale = "en";

        /// <summary>
        /// A made-up language with accented, longer text. It shows strings that bypass the catalog or do not fit.
        /// </summary>
        public const string PseudoLocale = "qps-ploc";

        private const string _ResourcePrefix = "Prima.Tui.Locales.";
        private const string _PseudoFrom = "aceinouyACEINOUY";
        private const string _PseudoTo = "àçéîñôûýÀÇÉÎÑÔÛÝ";

        private readonly List<IReadOnlyDictionary<string, string>> _Catalogs = new List<IReadOnlyDictionary<string, string>>();
        private readonly ConcurrentDictionary<string, bool> _MissingKeys = new ConcurrentDictionary<string, bool>(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, bool> _UsedKeys = new ConcurrentDictionary<string, bool>(StringComparer.Ordinal);

        /// <summary>
        /// Initializes a new instance of the <see cref="Localizer"/> class.
        /// </summary>
        /// <param name="locale">A language tag such as "en" or "de-CH". Unknown languages use English.</param>
        public Localizer(string locale = SourceLocale)
        {
            ArgumentException.ThrowIfNullOrEmpty(locale);

            Locale = locale;
            IsPseudo = string.Equals(locale, PseudoLocale, StringComparison.OrdinalIgnoreCase);
            Culture = ResolveCulture(IsPseudo ? SourceLocale : locale);

            foreach (string candidate in Candidates(IsPseudo ? SourceLocale : locale))
            {
                IReadOnlyDictionary<string, string>? catalog = ReadCatalog(candidate);
                if (catalog != null)
                {
                    _Catalogs.Add(catalog);
                }
            }
        }

        /// <summary>
        /// The language tag this catalog was created with.
        /// </summary>
        public string Locale { get; }

        /// <summary>
        /// The culture for numbers and dates.
        /// </summary>
        public CultureInfo Culture { get; }

        /// <summary>
        /// True for the <see cref="PseudoLocale"/>.
        /// </summary>
        public bool IsPseudo { get; }

        /// <summary>
        /// Languages that ship with the app.
        /// </summary>
        public static IReadOnlyList<string> AvailableLocales
        {
            get
            {
                return typeof(Localizer).Assembly.GetManifestResourceNames()
                    .Where(name => name.StartsWith(_ResourcePrefix, StringComparison.Ordinal))
                    .Select(name => Path.GetFileNameWithoutExtension(name.Substring(_ResourcePrefix.Length)))
                    .OrderBy(name => name, StringComparer.Ordinal)
                    .ToList();
            }
        }

        /// <summary>
        /// Keys that were looked up and exist in no catalog. Empty in a correct build.
        /// </summary>
        public IReadOnlyCollection<string> MissingKeys
        {
            get { return _MissingKeys.Keys.ToList(); }
        }

        /// <summary>
        /// Keys that were looked up.
        /// </summary>
        public IReadOnlyCollection<string> UsedKeys
        {
            get { return _UsedKeys.Keys.ToList(); }
        }

        /// <summary>
        /// The text for a key.
        /// </summary>
        /// <param name="key">The key.</param>
        /// <returns>The text, or the key itself when there is none.</returns>
        public string this[string key]
        {
            get { return Lookup(key); }
        }

        /// <summary>
        /// The text for a key that may not exist.
        /// </summary>
        /// <param name="key">The key.</param>
        /// <returns>The text, or null when there is none.</returns>
        public string? Find(string key)
        {
            ArgumentNullException.ThrowIfNull(key);
            foreach (IReadOnlyDictionary<string, string> catalog in _Catalogs)
            {
                if (catalog.ContainsKey(key))
                {
                    return Lookup(key);
                }
            }

            return null;
        }

        /// <summary>
        /// The text for a key with values filled in.
        /// </summary>
        /// <param name="key">The key.</param>
        /// <param name="values">Values for {0}, {1} and so on, formatted for <see cref="Culture"/>.</param>
        /// <returns>The text.</returns>
        public string Format(string key, params object?[] values)
        {
            return string.Format(Culture, Lookup(key), values);
        }

        /// <summary>
        /// Reads all keys and texts of a language that ships with the app.
        /// </summary>
        /// <param name="locale">The language.</param>
        /// <returns>The catalog, or null when the language does not ship.</returns>
        public static IReadOnlyDictionary<string, string>? ReadCatalog(string locale)
        {
            ArgumentException.ThrowIfNullOrEmpty(locale);

            Assembly assembly = typeof(Localizer).Assembly;
            using (Stream? stream = assembly.GetManifestResourceStream(_ResourcePrefix + locale + ".json"))
            {
                return stream == null ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
            }
        }

        private static IEnumerable<string> Candidates(string locale)
        {
            yield return locale;
            int dash = locale.IndexOf('-', StringComparison.Ordinal);
            if (dash > 0)
            {
                yield return locale.Substring(0, dash);
            }

            if (!string.Equals(locale, SourceLocale, StringComparison.Ordinal))
            {
                yield return SourceLocale;
            }
        }

        private static CultureInfo ResolveCulture(string locale)
        {
            try
            {
                return CultureInfo.GetCultureInfo(locale);
            }
            catch (CultureNotFoundException)
            {
                return CultureInfo.InvariantCulture;
            }
        }

        private static string Pseudo(string text)
        {
            StringBuilder builder = new StringBuilder("[");
            bool inPlaceholder = false;
            foreach (char character in text)
            {
                inPlaceholder = character == '{' || (inPlaceholder && character != '}');
                int index = inPlaceholder ? -1 : _PseudoFrom.IndexOf(character, StringComparison.Ordinal);
                builder.Append(index < 0 ? character : _PseudoTo[index]);
            }

            return builder.Append('~', Math.Max(1, text.Length / 4)).Append(']').ToString();
        }

        private string Lookup(string key)
        {
            ArgumentNullException.ThrowIfNull(key);

            _UsedKeys.TryAdd(key, true);
            foreach (IReadOnlyDictionary<string, string> catalog in _Catalogs)
            {
                if (catalog.TryGetValue(key, out string? text))
                {
                    return IsPseudo ? Pseudo(text) : text;
                }
            }

            _MissingKeys.TryAdd(key, true);
            return key;
        }
    }
}
