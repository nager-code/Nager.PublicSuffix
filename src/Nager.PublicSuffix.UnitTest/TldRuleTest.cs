using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.Models;
using Nager.PublicSuffix.UnitTest.Helpers;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Nager.PublicSuffix.UnitTest
{
    [TestClass]
    public class TldRuleTest
    {
        [TestMethod]
        [DataRow(null)]
        [DataRow("")]
        public void Constructor_EmptyRuleData_ThrowsArgumentException(string ruleData)
        {
            var exception = Assert.ThrowsExactly<ArgumentException>(() => new TldRule(ruleData));

            Assert.AreEqual("RuleData is empty", exception.Message);
        }

        [TestMethod]
        [DataRow("*com", "Wildcard syntax not correct")]
        [DataRow("*bar.foo", "Wildcard syntax not correct")]
        [DataRow("foo.b*r", "Wildcard syntax not correct")]
        [DataRow("**.foo", "Wildcard syntax not correct")]
        [DataRow(".com", "Rule contains empty part")]
        [DataRow("com.", "Rule contains empty part")]
        [DataRow("www..com", "Rule contains empty part")]
        //A wildcard is only valid as left-most label
        [DataRow("*.*.foo", "Wildcard is only allowed as left-most label")]
        [DataRow("bar.*.foo", "Wildcard is only allowed as left-most label")]
        [DataRow("a.b.web.*.foo", "Wildcard is only allowed as left-most label")]
        [DataRow("foo.*", "Wildcard is only allowed as left-most label")]
        [DataRow("!www.*.foo", "Wildcard is only allowed as left-most label")]
        //An exception rule excepts a domain from a wildcard rule, it has at least two labels and no wildcard
        [DataRow("!*.foo", "Exception rule must not contain a wildcard")]
        [DataRow("!", "Rule contains empty part")]
        [DataRow("!.com", "Rule contains empty part")]
        [DataRow("! .com", "Rule contains empty part")]
        [DataRow("!com", "Exception rule requires at least two labels")]
        [DataRow("!ck.", "Rule contains empty part")]
        [DataRow("www. .com", "Rule contains empty part")]
        //Characters that are not possible in a label, the data is not a public suffix list (html page, json)
        [DataRow("<!DOCTYPE", "Rule contains invalid character '<'")]
        [DataRow("<html>", "Rule contains invalid character '<'")]
        [DataRow("{\"error\":\"x\"}", "Rule contains invalid character '{'")]
        [DataRow("foo/bar.com", "Rule contains invalid character '/'")]
        [DataRow("foo:80", "Rule contains invalid character ':'")]
        [DataRow("co m", "Rule contains invalid character ' '")]
        [DataRow(" com", "Rule contains invalid character ' '")]
        [DataRow("com ", "Rule contains invalid character ' '")]
        [DataRow("co .uk", "Rule contains invalid character ' '")]
        [DataRow("co. uk", "Rule contains invalid character ' '")]
        [DataRow("\tcom", "Rule contains invalid character '\t'")]
        [DataRow(" ", "Rule contains empty part")]
        [DataRow("co\u3000m", "Rule contains invalid character '\u3000'")]
        //The exception marker is only valid as first character
        [DataRow("foo!bar", "Rule contains invalid character '!'")]
        [DataRow("www.!ck", "Rule contains invalid character '!'")]
        [DataRow("!!www.ck", "Rule contains invalid character '!'")]
        //A rule is converted with the mapping of IDNA like a domain, a rule that IDNA rejects can never match a domain
        [DataRow("xn--zz.com", "Rule contains invalid punycode or a character that IDNA does not allow")]
        [DataRow("*.xn--zz.com", "Rule contains invalid punycode or a character that IDNA does not allow")]
        [DataRow("!www.xn--zz.com", "Rule contains invalid punycode or a character that IDNA does not allow")]
        [DataRow("xn--example-.com", "Rule contains invalid punycode or a character that IDNA does not allow")]
        [DataRow("\u0301com", "Rule contains invalid punycode or a character that IDNA does not allow")]
        [DataRow("\uFF0A.com", "Rule contains invalid punycode or a character that IDNA does not allow")]
        [DataRow("a.\u00AD.com", "Rule contains empty part")]
        [DataRow("com\u3002", "Rule contains empty part")]
        [DataRow("\uFF0Ecom", "Rule contains empty part")]
        [DataRow("a\u2488com", "Rule contains invalid punycode or a character that IDNA does not allow")]
        public void Constructor_InvalidRuleData_ThrowsFormatException(string ruleData, string expectedMessage)
        {
            var exception = Assert.ThrowsExactly<FormatException>(() => new TldRule(ruleData));

            Assert.AreEqual(expectedMessage, exception.Message);
        }

        [TestMethod]
        [DataRow("com", "com", TldRuleType.Normal, 1)]
        [DataRow("co.uk", "co.uk", TldRuleType.Normal, 2)]
        [DataRow("COM", "com", TldRuleType.Normal, 1)]
        [DataRow("公司.cn", "公司.cn", TldRuleType.Normal, 2)]
        [DataRow("xn--55qx5d.cn", "公司.cn", TldRuleType.Normal, 2)]
        [DataRow("foo-bar_1.com", "foo-bar_1.com", TldRuleType.Normal, 2)]
        [DataRow("ไทย", "ไทย", TldRuleType.Normal, 1)]
        [DataRow("*.com", "*.com", TldRuleType.Wildcard, 2)]
        [DataRow("*", "*", TldRuleType.Wildcard, 1)]
        [DataRow("*.bar.foo", "*.bar.foo", TldRuleType.Wildcard, 3)]
        [DataRow("*.公司.cn", "*.公司.cn", TldRuleType.Wildcard, 3)]
        //The exclamation mark is not part of the name and the left-most label is not part of the public suffix
        [DataRow("!www.ck", "www.ck", TldRuleType.WildcardException, 1)]
        [DataRow("!city.kobe.jp", "city.kobe.jp", TldRuleType.WildcardException, 2)]
        public void Constructor_ValidRuleData_SetsNameTypeAndLabelCount(
            string ruleData,
            string expectedName,
            TldRuleType expectedType,
            int expectedLabelCount)
        {
            var tldRule = new TldRule(ruleData);

            Assert.AreEqual(expectedName, tldRule.Name);
            Assert.AreEqual(expectedType, tldRule.Type);
            Assert.AreEqual(expectedLabelCount, tldRule.LabelCount);
        }

        //ToString returns the rule as it is written in the list, with the exclamation mark of an exception rule
        [DataRow("com", "com")]
        [DataRow("CO.UK", "co.uk")]
        [DataRow("*.ck", "*.ck")]
        [DataRow("!www.ck", "!www.ck")]
        [DataRow("!City.Kobe.jp", "!city.kobe.jp")]
        [TestMethod]
        public void ToString_ValidRuleData_ReturnsRuleOfTheList(string ruleData, string expectedText)
        {
            var tldRule = new TldRule(ruleData);

            Assert.AreEqual(expectedText, tldRule.ToString());

            //The text creates the same rule
            var parsedTldRule = new TldRule(tldRule.ToString());
            Assert.AreEqual(tldRule, parsedTldRule);
            Assert.AreEqual(tldRule.Type, parsedTldRule.Type);
            Assert.AreEqual(tldRule.LabelCount, parsedTldRule.LabelCount);
        }

        /// <summary>
        /// Creates a rule name of the given length with labels of at most 63 characters
        /// </summary>
        private static string CreateRuleName(int length)
        {
            var name = string.Empty;
            while (name.Length < length)
            {
                var labelLength = Math.Min(63, length - name.Length - (name.Length == 0 ? 0 : 1));
                name += (name.Length == 0 ? string.Empty : ".") + new string('a', Math.Max(labelLength, 1));
            }

            return name;
        }

        //A rule is not longer than a domain, the exclamation mark of an exception rule is not counted
        [TestMethod]
        [DataRow("", 253)]
        [DataRow("*.", 251)]
        [DataRow("!", 253)]
        public void Constructor_RuleWithMaximumLength_IsValid(string prefix, int nameLength)
        {
            var ruleData = prefix + CreateRuleName(nameLength);

            var tldRule = new TldRule(ruleData);

            Assert.AreEqual(ruleData.TrimStart('!'), tldRule.Name);
            Assert.AreEqual(253, tldRule.Name.Length);
        }

        [TestMethod]
        [DataRow("", 254)]
        [DataRow("*.", 252)]
        [DataRow("!", 254)]
        [DataRow("", 100000)]
        public void Constructor_RuleLongerThanMaximum_ThrowsFormatException(string prefix, int nameLength)
        {
            var ruleData = prefix + CreateRuleName(nameLength);

            var exception = Assert.ThrowsExactly<FormatException>(() => new TldRule(ruleData));

            Assert.AreEqual("Rule is longer than 253 characters", exception.Message);
        }

        /// <summary>
        /// The labels of a domain are compared in their canonical form, a rule in another notation is converted to this form
        /// </summary>
        [TestMethod]
        //A label in punycode is decoded
        [DataRow("xn--55qx5d.cn", "\u516C\u53F8.cn", TldRuleType.Normal, 2)]
        [DataRow("XN--55QX5D.CN", "\u516C\u53F8.cn", TldRuleType.Normal, 2)]
        [DataRow("xn--mnchen-3ya.de", "m\u00FCnchen.de", TldRuleType.Normal, 2)]
        [DataRow("*.xn--55qx5d.cn", "*.\u516C\u53F8.cn", TldRuleType.Wildcard, 3)]
        [DataRow("!www.xn--55qx5d.cn", "www.\u516C\u53F8.cn", TldRuleType.WildcardException, 2)]
        //A letter with a combining mark becomes the composed letter (normalization form C)
        [DataRow("mu\u0308nchen.de", "m\u00FCnchen.de", TldRuleType.Normal, 2)]
        [DataRow("*.mu\u0308nchen.de", "*.m\u00FCnchen.de", TldRuleType.Wildcard, 3)]
        //Upper case outside of ASCII becomes lower case
        [DataRow("M\u00DCNCHEN.DE", "m\u00FCnchen.de", TldRuleType.Normal, 2)]
        //A fullwidth letter is replaced, an invisible character is removed
        [DataRow("\uFF43\uFF4F.\uFF55\uFF4B", "co.uk", TldRuleType.Normal, 2)]
        [DataRow("c\u00ADo.uk", "co.uk", TldRuleType.Normal, 2)]
        //A label separator of IDNA is a full stop
        [DataRow("co\uFF0Euk", "co.uk", TldRuleType.Normal, 2)]
        [DataRow("*.co\u3002uk", "*.co.uk", TldRuleType.Wildcard, 3)]
        [DataRow("!www\uFF61ck", "www.ck", TldRuleType.WildcardException, 1)]
        public void Constructor_RuleInOtherNotation_IsConvertedToCanonicalForm(
            string ruleData,
            string expectedName,
            TldRuleType expectedType,
            int expectedLabelCount)
        {
            var tldRule = new TldRule(ruleData);

            Assert.AreEqual(expectedName, tldRule.Name);
            Assert.AreEqual(expectedType, tldRule.Type);
            Assert.AreEqual(expectedLabelCount, tldRule.LabelCount);
        }

        /// <summary>
        /// The Public Suffix List contains every rule in its canonical form, the conversion does not change a rule of the list
        /// </summary>
        [TestMethod]
        public void Constructor_EveryRuleOfTheList_KeepsItsName()
        {
            var ruleCount = 0;
            var failures = new List<string>();

            foreach (var line in File.ReadLines(PublicSuffixListSnapshot.FilePath))
            {
                var ruleData = line.Trim();
                if (ruleData.Length == 0 || ruleData.StartsWith("//", StringComparison.Ordinal))
                {
                    continue;
                }

                ruleCount++;

                var tldRule = new TldRule(ruleData);
                var expectedName = ruleData.TrimStart('!');

                if (!string.Equals(expectedName, tldRule.Name, StringComparison.Ordinal))
                {
                    failures.Add($"{ruleData} has the name {tldRule.Name}");
                }
            }

            Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
            Assert.IsGreaterThan(9000, ruleCount);
        }

        [TestMethod]
        public void Equals_RuleInPunycodeAndUnicode_IsEqual()
        {
            var tldRule1 = new TldRule("xn--55qx5d.cn");
            var tldRule2 = new TldRule("\u516C\u53F8.cn");

            Assert.IsTrue(tldRule1.Equals(tldRule2));
            Assert.AreEqual(tldRule1.GetHashCode(), tldRule2.GetHashCode());
        }

        [TestMethod]
        public void Constructor_WithoutDivision_UsesUnknownDivision()
        {
            var tldRule = new TldRule("com");

            Assert.AreEqual(TldRuleDivision.Unknown, tldRule.Division);
        }

        [TestMethod]
        [DataRow(TldRuleDivision.ICANN)]
        [DataRow(TldRuleDivision.Private)]
        [DataRow(TldRuleDivision.Unknown)]
        public void Constructor_WithDivision_SetsDivision(TldRuleDivision division)
        {
            var tldRule = new TldRule("*.web.foo", division);

            Assert.AreEqual(division, tldRule.Division);
        }

        /// <summary>
        /// With the turkish culture a culture sensitive lower case of I is the dotless ı
        /// </summary>
        [TestMethod]
        [DataRow("INFO", "info")]
        [DataRow("*.KIWI", "*.kiwi")]
        [DataRow("!WWW.CI", "www.ci")]
        public void Constructor_UpperCaseRuleData_IsLowerCasedIndependentOfCulture(string ruleData, string expectedName)
        {
            var currentCulture = CultureInfo.CurrentCulture;
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");

            try
            {
                var tldRule = new TldRule(ruleData);

                Assert.AreEqual(expectedName, tldRule.Name);
            }
            finally
            {
                CultureInfo.CurrentCulture = currentCulture;
            }
        }

        [TestMethod]
        public void Equals_SameName_IsEqual()
        {
            var tldRule1 = new TldRule("co.uk", TldRuleDivision.ICANN);
            var tldRule2 = new TldRule("CO.UK", TldRuleDivision.Unknown);

            Assert.IsTrue(tldRule1.Equals(tldRule2));
            Assert.IsTrue(tldRule1.Equals((object)tldRule2));
            Assert.AreEqual(tldRule1.GetHashCode(), tldRule2.GetHashCode());
        }

        [TestMethod]
        public void Equals_DifferentNameOrType_IsNotEqual()
        {
            var tldRule = new TldRule("co.uk");

            Assert.IsFalse(tldRule.Equals(new TldRule("uk")));
            Assert.IsFalse(tldRule.Equals(new TldRule("*.uk")));

            //The exception rule has the same name but is not the same rule
            var exceptionRule = new TldRule("!co.uk");
            Assert.AreEqual(tldRule.Name, exceptionRule.Name);
            Assert.IsFalse(tldRule.Equals(exceptionRule));
            Assert.IsFalse(tldRule.Equals((object)exceptionRule));
            Assert.IsFalse(exceptionRule.Equals(tldRule));
            Assert.IsTrue(exceptionRule.Equals(new TldRule("!CO.UK")));
            Assert.AreEqual(exceptionRule.GetHashCode(), new TldRule("!CO.UK").GetHashCode());
            Assert.IsFalse(tldRule.Equals((TldRule)null));
            Assert.IsFalse(tldRule.Equals((object)null));
            Assert.IsFalse(tldRule.Equals("co.uk"));
        }
    }
}
