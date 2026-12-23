#if !NET

namespace System.Runtime.CompilerServices
{
    /// <summary>
    /// Indicates that a parameter captures the expression passed for another parameter as a string.
    /// </summary>
    /// <remarks>
    /// The attribute is not part of .NET Standard, the compiler only requires a type with this name.
    /// </remarks>
    [AttributeUsage(AttributeTargets.Parameter, AllowMultiple = false, Inherited = false)]
    internal sealed class CallerArgumentExpressionAttribute : Attribute
    {
        /// <summary>
        /// Initializes the attribute with the name of the parameter whose expression is captured
        /// </summary>
        /// <param name="parameterName">The name of the parameter</param>
        public CallerArgumentExpressionAttribute(string parameterName)
        {
            this.ParameterName = parameterName;
        }

        /// <summary>
        /// The name of the parameter whose expression is captured
        /// </summary>
        public string ParameterName { get; }
    }
}
#endif
