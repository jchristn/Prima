namespace Test.Shared
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using Touchstone.Core;

    /// <summary>
    /// Creates test cases for the terminal app.
    /// </summary>
    internal static class TuiCase
    {
        /// <summary>
        /// A case that needs nothing.
        /// </summary>
        internal static TestCaseDescriptor Plain(string suiteId, string caseId, string displayName, Action test)
        {
            return new TestCaseDescriptor(
                suiteId: suiteId,
                caseId: caseId,
                displayName: displayName,
                executeAsync: token =>
                {
                    token.ThrowIfCancellationRequested();
                    test();
                    return Task.CompletedTask;
                });
        }

        /// <summary>
        /// A case with a folder of its own.
        /// </summary>
        internal static TestCaseDescriptor Folder(string suiteId, string caseId, string displayName, Action<string, CancellationToken> test)
        {
            return new TestCaseDescriptor(
                suiteId: suiteId,
                caseId: caseId,
                displayName: displayName,
                executeAsync: token => Task.Run(
                    () =>
                    {
                        using TestPathScope scope = new TestPathScope("prima tui");
                        test(scope.PathValue, token);
                    },
                    token));
        }

        /// <summary>
        /// A case with the running app on a terminal of 80 by 24.
        /// </summary>
        internal static TestCaseDescriptor App(string suiteId, string caseId, string displayName, Action<TuiDriver, string> test, int width = 80, int height = 24)
        {
            return Folder(suiteId, caseId, displayName, (folder, token) =>
            {
                using TuiDriver driver = TuiDriver.Start(folder, token, width, height);
                test(driver, folder);
                TestAssertion.True(driver.Host.Failure == null, "The app should not have failed: " + driver.Host.Failure);
            });
        }
    }
}
