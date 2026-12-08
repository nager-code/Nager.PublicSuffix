using System;

namespace Nager.PublicSuffix.Exceptions
{
    /// <summary>
    /// Parse Exception
    /// </summary>
    /// <remarks>The library no longer throws this exception, <see cref="IDomainParser.Parse(string)"/> returns null for an invalid domain.</remarks>
    [Obsolete("The library no longer throws this exception, Parse returns null for an invalid domain")]
    public class ParseException : Exception
    {
        /// <summary>
        /// Parse Exception
        /// </summary>
        /// <param name="errorMessage"></param>
        public ParseException(string errorMessage) : base(errorMessage)
        {
        }
    }
}
