namespace Test.Automated
{
    using System.Threading.Tasks;

    using Test.Shared;
    using Touchstone.Cli;

    /// <summary>
    /// Console entry point for running all shared Touchstone suites.
    /// </summary>
    public static class Program
    {
        /// <summary>
        /// Runs all shared tests and returns the Touchstone exit code.
        /// </summary>
        /// <param name="args">Command-line arguments. Use --results &lt;path&gt; to export JSON results.</param>
        /// <returns>0 when all tests pass; otherwise 1.</returns>
        public static async Task<int> Main(string[] args)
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

            ConsoleResultSink sink = new ConsoleResultSink();

            return await ConsoleRunner.RunAsync(
                    PrimaSuites.All,
                    sink,
                    resultsPath)
                .ConfigureAwait(false);
        }
    }
}
