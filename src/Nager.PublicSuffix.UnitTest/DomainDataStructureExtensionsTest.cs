using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.Extensions;
using Nager.PublicSuffix.Models;
using System.Linq;

namespace Nager.PublicSuffix.UnitTest
{
    [TestClass]
    public class DomainDataStructureExtensionsTest
    {
        [TestMethod]
        public void GetRulesTest()
        {
            var structure = new DomainDataStructure("");
            var rulesIn = new[]
            {
                new TldRule("foo", TldRuleDivision.Private),
                new TldRule("bar", TldRuleDivision.Private ),
                new TldRule("to.gov.br", TldRuleDivision.ICANN),
                new TldRule("*.bd", TldRuleDivision.ICANN),
                new TldRule("un.known", TldRuleDivision.Unknown)
            };

            structure.AddRules(rulesIn);

            var rulesOut = structure.GetRules().ToArray();

            CollectionAssert.AreEqual(rulesIn, rulesOut);
        }

        [TestMethod]
        public void AddRuleTest()
        {
            var structure = new DomainDataStructure("*");
            var rule1 = new TldRule("uk");
            var rule2 = new TldRule("co.uk");
            var rule3 = new TldRule("*.kobe.jp");

            structure.AddRule(rule2);
            structure.AddRule(rule1);
            structure.AddRule(rule3);

            Assert.HasCount(2, structure.Nested);

            var uk = structure.Nested["uk"];
            Assert.AreEqual("uk", uk.Domain);
            Assert.AreSame(rule1, uk.TldRule);
            Assert.HasCount(1, uk.Nested);
            Assert.AreEqual("co", uk.Nested["co"].Domain);
            Assert.AreSame(rule2, uk.Nested["co"].TldRule);

            var jp = structure.Nested["jp"];
            Assert.IsNull(jp.TldRule);
            Assert.IsNull(jp.Nested["kobe"].TldRule);
            Assert.AreSame(rule3, jp.Nested["kobe"].Nested["*"].TldRule);
        }

        [TestMethod]
        public void NestedOfLeafTest()
        {
            var structure = new DomainDataStructure("*");
            structure.AddRule(new TldRule("com"));

            var leaf = structure.Nested["com"];

            Assert.IsNotNull(leaf.Nested);
            Assert.IsEmpty(leaf.Nested);
            Assert.IsEmpty(leaf.GetRules().ToArray());
        }
    }
}
