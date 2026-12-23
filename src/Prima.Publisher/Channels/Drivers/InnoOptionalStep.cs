namespace Prima.Publisher.Channels.Drivers
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json;
    using Prima.Publisher.Manifest;

    /// <summary>
    /// An optional step the Windows installer offers as a checkbox: a bundled program run when setup finishes, for
    /// example to download a large optional part, and optionally again when the app is uninstalled. Configured in the
    /// <c>inno</c> channel's <c>optionalSteps</c> option.
    /// </summary>
    public sealed class InnoOptionalStep
    {
        /// <summary>The Inno task name: letters, digits and underscores.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>The checkbox text.</summary>
        public string Description { get; set; } = string.Empty;

        /// <summary>The heading the checkbox is shown under.</summary>
        public string Group { get; set; } = "Optional downloads:";

        /// <summary>The runtimes this step applies to; empty means every runtime of the channel.</summary>
        public List<string> Runtimes { get; set; } = new List<string>();

        /// <summary>The program to run, relative to the install folder, such as prima.exe.</summary>
        public string File { get; set; } = string.Empty;

        /// <summary>The program's arguments after setup.</summary>
        public string Parameters { get; set; } = string.Empty;

        /// <summary>The status line setup shows while the program runs.</summary>
        public string StatusMessage { get; set; } = string.Empty;

        /// <summary>
        /// A file (Inno constants allowed, such as <c>{sys}\nvidia-smi.exe</c>) that must exist for the checkbox to be
        /// shown, or empty to always show it.
        /// </summary>
        public string ShowWhenFileExists { get; set; } = string.Empty;

        /// <summary>Whether the checkbox starts unchecked.</summary>
        public bool Unchecked { get; set; }

        /// <summary>The program's arguments when the app is uninstalled, or empty to run nothing then.</summary>
        public string UninstallParameters { get; set; } = string.Empty;

        /// <summary>
        /// Reads the steps of the <c>optionalSteps</c> option that apply to a runtime.
        /// </summary>
        /// <param name="config">The inno channel's config.</param>
        /// <param name="rid">The runtime the installer is for.</param>
        /// <returns>The steps, in the order configured.</returns>
        /// <exception cref="ManifestValidationException">A step is missing its name, description or file.</exception>
        public static List<InnoOptionalStep> For(ChannelConfig config, string rid)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            List<InnoOptionalStep> steps = new List<InnoOptionalStep>();
            if (config.Options == null || !config.Options.TryGetValue("optionalSteps", out JsonElement list) || list.ValueKind != JsonValueKind.Array)
            {
                return steps;
            }

            foreach (JsonElement item in list.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) throw new ManifestValidationException(new List<string> { "inno optionalSteps: every step must be an object." });
                InnoOptionalStep step = new InnoOptionalStep
                {
                    Name = Text(item, "name"),
                    Description = Text(item, "description"),
                    Group = Text(item, "group", "Optional downloads:"),
                    File = Text(item, "file"),
                    Parameters = Text(item, "parameters"),
                    StatusMessage = Text(item, "statusMessage"),
                    ShowWhenFileExists = Text(item, "showWhenFileExists"),
                    UninstallParameters = Text(item, "uninstallParameters"),
                    Unchecked = item.TryGetProperty("unchecked", out JsonElement unchecked_) && unchecked_.ValueKind == JsonValueKind.True
                };

                if (item.TryGetProperty("runtimes", out JsonElement runtimes) && runtimes.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement runtime in runtimes.EnumerateArray())
                    {
                        if (runtime.ValueKind == JsonValueKind.String) step.Runtimes.Add(runtime.GetString() ?? string.Empty);
                    }
                }

                List<string> problems = new List<string>();
                if (!IsTaskName(step.Name)) problems.Add("inno optionalSteps: 'name' must be letters, digits and underscores (got '" + step.Name + "').");
                if (string.IsNullOrWhiteSpace(step.Description)) problems.Add("inno optionalSteps '" + step.Name + "': 'description' is required.");
                if (string.IsNullOrWhiteSpace(step.File)) problems.Add("inno optionalSteps '" + step.Name + "': 'file' is required.");
                if (problems.Count > 0) throw new ManifestValidationException(problems);

                if (step.Runtimes.Count == 0 || step.Runtimes.Contains(rid)) steps.Add(step);
            }

            return steps;
        }

        private static string Text(JsonElement item, string key, string fallback = "")
        {
            return item.TryGetProperty(key, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? fallback : fallback;
        }

        private static bool IsTaskName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            foreach (char c in name)
            {
                if (!(c == '_' || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))) return false;
            }

            return true;
        }
    }
}
