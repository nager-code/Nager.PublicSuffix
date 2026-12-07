using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.DomainNormalizers;

namespace Nager.PublicSuffix.UnitTest.RealRules
{
    [TestClass]
    public class PublicSuffixTestsWithIdnMappingNormalization : PublicSuffixTest
    {
        protected override IDomainNormalizer CreateDomainNormalizer()
        {
            return new IdnMappingDomainNormalizer();
        }
    }
}
