#if NETSTANDARD2_0

namespace System.Diagnostics.CodeAnalysis
{
    /// <summary>
    /// Specifies that an output is not null even if the corresponding type allows it, for example a parameter that is checked by the method.
    /// </summary>
    /// <remarks>
    /// The attribute is not part of netstandard2.0, the compiler only requires a type with this name.
    /// </remarks>
    [AttributeUsage(AttributeTargets.Field | AttributeTargets.Parameter | AttributeTargets.Property | AttributeTargets.ReturnValue, Inherited = false)]
    internal sealed class NotNullAttribute : Attribute
    {
    }
}
#endif
