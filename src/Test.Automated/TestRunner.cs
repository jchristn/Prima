namespace Test.Automated
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Linq;

    /// <summary>
    /// Runs automated tests and tracks results.
    /// </summary>
    public class TestRunner
    {
        private readonly List<TestResult> _results = new List<TestResult>();

        /// <summary>
        /// Gets all test results.
        /// </summary>
        public IReadOnlyList<TestResult> Results => _results;

        /// <summary>
        /// Gets the count of passed tests.
        /// </summary>
        public int PassedCount => _results.Count(r => r.Passed);

        /// <summary>
        /// Gets the count of failed tests.
        /// </summary>
        public int FailedCount => _results.Count(r => !r.Passed);

        /// <summary>
        /// Runs a test step and records the result.
        /// </summary>
        /// <param name="stepName">Name of the test step.</param>
        /// <param name="action">The action to execute.</param>
        /// <returns>The test result.</returns>
        public TestResult RunStep(string stepName, Action action)
        {
            Console.WriteLine();
            Console.WriteLine($"[TEST] {stepName}");
            Console.WriteLine(new string('-', 60));

            Stopwatch stopwatch = Stopwatch.StartNew();
            TestResult result = new TestResult { StepName = stepName };

            try
            {
                action();
                stopwatch.Stop();

                result.Passed = true;
                result.ElapsedMilliseconds = stopwatch.ElapsedMilliseconds;
                result.Message = "Completed successfully";

                Console.WriteLine();
                Console.WriteLine($"[PASS] {stepName}");
                Console.WriteLine($"       Time: {result.ElapsedMilliseconds:N0} ms");
            }
            catch (Exception ex)
            {
                stopwatch.Stop();

                result.Passed = false;
                result.ElapsedMilliseconds = stopwatch.ElapsedMilliseconds;
                result.Message = ex.Message;
                result.Exception = ex;

                Console.WriteLine();
                Console.WriteLine($"[FAIL] {stepName}");
                Console.WriteLine($"       Time: {result.ElapsedMilliseconds:N0} ms");
                Console.WriteLine($"       Error: {ex.Message}");
            }

            _results.Add(result);
            return result;
        }

        /// <summary>
        /// Runs a test step that returns a value and records the result.
        /// </summary>
        /// <typeparam name="T">The return type.</typeparam>
        /// <param name="stepName">Name of the test step.</param>
        /// <param name="func">The function to execute.</param>
        /// <param name="result">The returned value.</param>
        /// <returns>The test result.</returns>
        public TestResult RunStep<T>(string stepName, Func<T> func, out T? result)
        {
            Console.WriteLine();
            Console.WriteLine($"[TEST] {stepName}");
            Console.WriteLine(new string('-', 60));

            Stopwatch stopwatch = Stopwatch.StartNew();
            TestResult testResult = new TestResult { StepName = stepName };
            result = default;

            try
            {
                result = func();
                stopwatch.Stop();

                testResult.Passed = true;
                testResult.ElapsedMilliseconds = stopwatch.ElapsedMilliseconds;
                testResult.Message = "Completed successfully";

                Console.WriteLine();
                Console.WriteLine($"[PASS] {stepName}");
                Console.WriteLine($"       Time: {testResult.ElapsedMilliseconds:N0} ms");
            }
            catch (Exception ex)
            {
                stopwatch.Stop();

                testResult.Passed = false;
                testResult.ElapsedMilliseconds = stopwatch.ElapsedMilliseconds;
                testResult.Message = ex.Message;
                testResult.Exception = ex;

                Console.WriteLine();
                Console.WriteLine($"[FAIL] {stepName}");
                Console.WriteLine($"       Time: {testResult.ElapsedMilliseconds:N0} ms");
                Console.WriteLine($"       Error: {ex.Message}");
            }

            _results.Add(testResult);
            return testResult;
        }

        /// <summary>
        /// Prints a summary of all test results.
        /// </summary>
        public void PrintSummary()
        {
            Console.WriteLine();
            Console.WriteLine(new string('=', 60));
            Console.WriteLine("TEST SUMMARY");
            Console.WriteLine(new string('=', 60));
            Console.WriteLine();

            long totalTime = _results.Sum(r => r.ElapsedMilliseconds);

            Console.WriteLine($"Total Tests:  {_results.Count}");
            Console.WriteLine($"Passed:       {PassedCount}");
            Console.WriteLine($"Failed:       {FailedCount}");
            Console.WriteLine($"Total Time:   {totalTime:N0} ms");
            Console.WriteLine();

            if (FailedCount > 0)
            {
                Console.WriteLine("FAILED TESTS:");
                foreach (TestResult result in _results.Where(r => !r.Passed))
                {
                    Console.WriteLine($"  - {result.StepName}: {result.Message}");
                }
                Console.WriteLine();
            }

            Console.WriteLine("DETAILED RESULTS:");
            Console.WriteLine();
            Console.WriteLine($"{"Step",-40} {"Result",-8} {"Time (ms)",10}");
            Console.WriteLine(new string('-', 60));

            foreach (TestResult result in _results)
            {
                string status = result.Passed ? "PASS" : "FAIL";
                Console.WriteLine($"{result.StepName,-40} {status,-8} {result.ElapsedMilliseconds,10:N0}");
            }

            Console.WriteLine(new string('-', 60));
            Console.WriteLine($"{"TOTAL",-40} {"",-8} {totalTime,10:N0}");
            Console.WriteLine();

            if (FailedCount == 0)
            {
                Console.WriteLine("ALL TESTS PASSED!");
            }
            else
            {
                Console.WriteLine($"TESTS FAILED: {FailedCount} of {_results.Count}");
            }
        }
    }
}
