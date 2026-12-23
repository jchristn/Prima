namespace Prima.Publisher.Manifest
{
    using System;
    using System.Collections.Generic;

    /// <summary>Raised when a manifest fails validation.</summary>
    public sealed class ManifestValidationException : Exception
    {
        /// <summary>The list of validation problems.</summary>
        public IReadOnlyList<string> Errors { get; }

        /// <summary>
        /// Initializes a new instance of the <see cref="ManifestValidationException"/> class.
        /// </summary>
        /// <param name="errors">The collected validation problems.</param>
        public ManifestValidationException(IReadOnlyList<string> errors)
            : base("publisher.json is invalid:" + Environment.NewLine + "  - " + string.Join(Environment.NewLine + "  - ", errors))
        {
            Errors = errors;
        }
    }
}
