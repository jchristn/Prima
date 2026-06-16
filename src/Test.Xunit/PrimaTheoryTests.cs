namespace Test.Xunit
{
    using System.Threading;
    using System.Threading.Tasks;

    using Test.Shared;
    using Touchstone.Core;
    using Touchstone.XunitAdapter;
    using global::Xunit;

    /// <summary>
    /// xUnit theory-style host exposing each shared descriptor as a test row.
    /// </summary>
    public sealed class PrimaTheoryTests
    {
        /// <summary>
        /// Provides non-skipped shared test cases.
        /// </summary>
        /// <returns>Theory rows for shared test cases.</returns>
        public static TheoryData<TestCaseDescriptor> TestCases()
        {
            return new TouchstoneTheoryData(PrimaSuites.All);
        }

        /// <summary>
        /// Runs one shared descriptor.
        /// </summary>
        /// <param name="testCase">Test case descriptor.</param>
        [Theory]
        [MemberData(nameof(TestCases))]
        public async Task RunTest(TestCaseDescriptor testCase)
        {
            if (testCase.Skip)
            {
                return;
            }

            await testCase.ExecuteAsync(CancellationToken.None);
        }
    }
}
