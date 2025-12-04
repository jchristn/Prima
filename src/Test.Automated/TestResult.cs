namespace Test.Automated
{
    using System;

    /// <summary>
    /// Result of a single test step.
    /// </summary>
    public class TestResult
    {
        /// <summary>
        /// Gets or sets the name of the test step.
        /// </summary>
        public string StepName { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets whether the test passed.
        /// </summary>
        public bool Passed { get; set; }

        /// <summary>
        /// Gets or sets the elapsed time in milliseconds.
        /// </summary>
        public long ElapsedMilliseconds { get; set; }

        /// <summary>
        /// Gets or sets an optional message with details.
        /// </summary>
        public string Message { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the exception if the test failed.
        /// </summary>
        public Exception? Exception { get; set; }
    }
}
