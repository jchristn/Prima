namespace Prima.Core.Gpu
{
    using System;

    /// <summary>
    /// A GPU support pack could not be installed, with a message that says why and what to do.
    /// </summary>
    public sealed class GpuPackException : Exception
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="GpuPackException"/> class.
        /// </summary>
        public GpuPackException()
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="GpuPackException"/> class.
        /// </summary>
        /// <param name="message">What went wrong and what to do.</param>
        public GpuPackException(string message)
            : base(message)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="GpuPackException"/> class.
        /// </summary>
        /// <param name="message">What went wrong and what to do.</param>
        /// <param name="innerException">The cause.</param>
        public GpuPackException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
