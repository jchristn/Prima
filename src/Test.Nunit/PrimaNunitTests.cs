namespace Test.Nunit
{
    using System.Collections;
    using System.Threading;
    using System.Threading.Tasks;

    using NUnit.Framework;
    using Test.Shared;
    using Touchstone.Core;
    using Touchstone.NunitAdapter;

    /// <summary>
    /// NUnit TestCaseSource host exposing each shared descriptor as a test case.
    /// </summary>
    [TestFixture]
    public sealed class PrimaNunitTests
    {
        /// <summary>
        /// Provides non-skipped shared test cases.
        /// </summary>
        /// <returns>Test case source for shared descriptors.</returns>
        public static IEnumerable TestCases()
        {
            return new TouchstoneTestCaseSource(PrimaSuites.All);
        }

        /// <summary>
        /// Runs one shared descriptor.
        /// </summary>
        /// <param name="testCase">Test case descriptor.</param>
        [Test]
        [TestCaseSource(nameof(TestCases))]
        public async Task RunTest(TestCaseDescriptor testCase)
        {
            await testCase.ExecuteAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }
}
