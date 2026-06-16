using Test.Shared;
using Touchstone.Cli;

string? resultsPath = null;

for (int index = 0; index < args.Length; index++)
{
    if (args[index] == "--results" && index + 1 < args.Length)
    {
        resultsPath = args[index + 1];
        break;
    }
}

return await ConsoleRunner.RunAsync(PrimaSuites.All, resultsPath: resultsPath);
