namespace Test.Automated
{
    using System;
    using System.Reflection;
    using System.Threading.Tasks;

    using Test.Shared;
    using Touchstone.Cli;

    internal static class Program
    {
        private const int MaximumDescriptionWidth = 72;
        private const int MinimumDescriptionWidth = 40;
        private const int ResultColumnWidth = 6;
        private const int RuntimeColumnWidth = 8;
        private const int SeparatorWidth = 4;

        private static async Task<int> Main(string[] args)
        {
            string? resultsPath = null;

            for (int index = 0; index < args.Length; index++)
            {
                if (args[index] == "--results" && index + 1 < args.Length)
                {
                    resultsPath = args[index + 1];
                    break;
                }
            }

            ConsoleResultSink sink = CreateConsoleSink();

            return await ConsoleRunner.RunAsync(
                    PrimaSuites.All,
                    sink,
                    resultsPath: resultsPath)
                .ConfigureAwait(false);
        }

        private static ConsoleResultSink CreateConsoleSink()
        {
            ConsoleResultSink sink = new ConsoleResultSink();
            ClampDescriptionWidth(sink);
            return sink;
        }

        private static void ClampDescriptionWidth(ConsoleResultSink sink)
        {
            // Touchstone 0.1.12 sizes this column from Console.WindowWidth; clamp it so very wide terminals do not wrap copied output.
            FieldInfo? field = typeof(ConsoleResultSink).GetField(
                "_DescriptionWidth",
                BindingFlags.Instance | BindingFlags.NonPublic);

            if (field == null)
            {
                return;
            }

            field.SetValue(sink, GetDescriptionWidth());
        }

        private static int GetDescriptionWidth()
        {
            int maximumWidth = MaximumDescriptionWidth;

            try
            {
                if (!Console.IsOutputRedirected)
                {
                    maximumWidth = Math.Min(
                        maximumWidth,
                        Console.WindowWidth - ResultColumnWidth - RuntimeColumnWidth - SeparatorWidth);
                }
            }
            catch (Exception ex) when (
                ex is ArgumentOutOfRangeException
                || ex is InvalidOperationException
                || ex is PlatformNotSupportedException)
            {
                maximumWidth = MaximumDescriptionWidth;
            }

            return Math.Max(MinimumDescriptionWidth, maximumWidth);
        }
    }
}
