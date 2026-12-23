using System;

namespace Nager.PublicSuffix.Exceptions
{
    /// <summary>
    /// Rule Load Exception
    /// </summary>
    public sealed class RuleLoadException : Exception
    {
        /// <summary>
        /// Rule Load Exception
        /// </summary>
        /// <param name="errorMessage"></param>
        public RuleLoadException(string errorMessage) : base(errorMessage)
        {
        }

        /// <summary>
        /// Rule Load Exception
        /// </summary>
        /// <param name="errorMessage"></param>
        /// <param name="innerException">The cause of the failure</param>
        public RuleLoadException(string errorMessage, Exception innerException) : base(errorMessage, innerException)
        {
        }
    }
}
