#if !NET
using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Nager.PublicSuffix
{
    /// <summary>
    /// <c>ArgumentNullException.ThrowIfNull</c> is only available as of .NET 6
    /// </summary>
    /// <remarks>
    /// The extension member of C# 14 adds the method to the class, the code is the same for every build.
    /// The namespace is the root namespace of the library, every file of the library finds the method without a using directive.
    /// </remarks>
    internal static class ArgumentNullExceptionPolyfill
    {
        extension(ArgumentNullException)
        {
            /// <summary>
            /// Throws an <see cref="ArgumentNullException"/> if <paramref name="argument"/> is <c>null</c>
            /// </summary>
            /// <param name="argument">The argument to check</param>
            /// <param name="paramName">The name of the parameter, the compiler passes the expression of <paramref name="argument"/></param>
            /// <exception cref="ArgumentNullException"><paramref name="argument"/> is <c>null</c></exception>
            public static void ThrowIfNull(
                [NotNull] object? argument,
                [CallerArgumentExpression(nameof(argument))] string? paramName = null)
            {
                if (argument is null)
                {
                    throw new ArgumentNullException(paramName);
                }
            }
        }
    }
}
#endif
