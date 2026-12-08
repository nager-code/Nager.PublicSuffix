using Microsoft.Extensions.Configuration;
using System.Collections.Generic;

namespace Nager.PublicSuffix.UnitTest.Helpers
{
    internal static class ConfigurationHelper
    {
        /// <summary>
        /// Create a configuration with a single <c>Nager:PublicSuffix</c> setting
        /// </summary>
        public static IConfiguration Create(string key, string value)
        {
            return new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string> { [$"Nager:PublicSuffix:{key}"] = value })
                .Build();
        }
    }
}
