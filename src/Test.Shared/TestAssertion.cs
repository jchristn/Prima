namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading.Tasks;

    internal static class TestAssertion
    {
        internal static void True(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }

        internal static void False(bool condition, string message)
        {
            if (condition)
            {
                throw new InvalidOperationException(message);
            }
        }

        internal static T NotNull<T>(T? value, string message)
            where T : class
        {
            if (value == null)
            {
                throw new InvalidOperationException(message);
            }

            return value;
        }

        internal static void Equal<T>(T expected, T actual, string message)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
            {
                throw new InvalidOperationException(
                    message + " Expected '" + expected + "' but got '" + actual + "'.");
            }
        }

        internal static void NotEqual<T>(T unexpected, T actual, string message)
        {
            if (EqualityComparer<T>.Default.Equals(unexpected, actual))
            {
                throw new InvalidOperationException(
                    message + " Value should not be '" + unexpected + "'.");
            }
        }

        internal static void Contains<T>(T expected, IEnumerable<T> values, string message)
        {
            if (!values.Contains(expected))
            {
                throw new InvalidOperationException(message);
            }
        }

        internal static T IsType<T>(object? value, string message)
            where T : class
        {
            if (value is not T typed)
            {
                throw new InvalidOperationException(message);
            }

            return typed;
        }

        internal static void Throws<TException>(Action action, string message)
            where TException : Exception
        {
            try
            {
                action();
            }
            catch (TException)
            {
                return;
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException(
                    message + " Expected exception '" + typeof(TException).Name +
                    "' but got '" + exception.GetType().Name + "'.",
                    exception);
            }

            throw new InvalidOperationException(
                message + " Expected exception '" + typeof(TException).Name + "' was not thrown.");
        }

        internal static async Task ThrowsAsync<TException>(Func<Task> action, string message)
            where TException : Exception
        {
            try
            {
                await action().ConfigureAwait(false);
            }
            catch (TException)
            {
                return;
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException(
                    message + " Expected exception '" + typeof(TException).Name +
                    "' but got '" + exception.GetType().Name + "'.",
                    exception);
            }

            throw new InvalidOperationException(
                message + " Expected exception '" + typeof(TException).Name + "' was not thrown.");
        }
    }
}
