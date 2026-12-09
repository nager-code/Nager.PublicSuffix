using Microsoft.VisualStudio.TestTools.UnitTesting;
using Nager.PublicSuffix.Unicode;
using Nager.PublicSuffix.UnitTest.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Nager.PublicSuffix.UnitTest.Unicode
{
    [TestClass]
    public class PunycodeTest
    {
        private static string Decode(string encodedLabel)
        {
            //The label is decoded inside of a longer text, as in a domain
            var text = $"xn--{encodedLabel}.com";

            return Punycode.TryDecode(text, 4, encodedLabel.Length, out var label) ? label : null;
        }

        [TestMethod]
        [DataRow("mnchen-3ya", "m\u00FCnchen")]
        [DataRow("tda", "\u00FC")]
        [DataRow("fa-hia", "fa\u00DF")]
        [DataRow("85x722f", "\u98DF\u72EE")]
        [DataRow("55qx5d", "\u516C\u53F8")]
        [DataRow("4db", "\u05D0")]
        [DataRow("e28h", "\U0001F600")]
        [DataRow("a", "\u0080")]
        //Only the last hyphen is the delimiter
        [DataRow("a-b-joa", "a-b\u00FC")]
        [DataRow("--eha", "-\u00FC")]
        [DataRow("---yka", "--\u00FC")]
        //The digits are case-insensitive, the characters in front of the delimiter are not changed
        [DataRow("MNCHEN-3YA", "M\u00FCNCHEN")]
        [DataRow("TDA", "\u00FC")]
        //Without a character outside of ASCII the delimiter is the last character
        [DataRow("abc-", "abc")]
        [DataRow("", "")]
        public void TryDecode_ValidLabel_ReturnsLabel(string encodedLabel, string expectedLabel)
        {
            Assert.AreEqual(expectedLabel, Decode(encodedLabel));
        }

        [TestMethod]
        //The examples of RFC 3492, section 7.1
        [DataRow("egbpdaj6bu4bxfgehfvwxn", "\u0644\u064A\u0647\u0645\u0627\u0628\u062A\u0643\u0644\u0645\u0648\u0634\u0639\u0631\u0628\u064A\u061F")]
        [DataRow("ihqwcrb4cv8a8dqg056pqjye", "\u4ED6\u4EEC\u4E3A\u4EC0\u4E48\u4E0D\u8BF4\u4E2D\u6587")]
        [DataRow("Proprostnemluvesky-uyb24dma41a", "Pro\u010Dprost\u011Bnemluv\u00ED\u010Desky")]
        [DataRow("4dbcagdahymbxekheh6e0a7fei0b", "\u05DC\u05DE\u05D4\u05D4\u05DD\u05E4\u05E9\u05D5\u05D8\u05DC\u05D0\u05DE\u05D3\u05D1\u05E8\u05D9\u05DD\u05E2\u05D1\u05E8\u05D9\u05EA")]
        [DataRow("n8jok5ay5dzabd5bym9f0cm5685rrjetr6pdxa", "\u306A\u305C\u307F\u3093\u306A\u65E5\u672C\u8A9E\u3092\u8A71\u3057\u3066\u304F\u308C\u306A\u3044\u306E\u304B")]
        [DataRow("PorqunopuedensimplementehablarenEspaol-fmd56a", "Porqu\u00E9nopuedensimplementehablarenEspa\u00F1ol")]
        [DataRow("3B-ww4c5e180e575a65lsy2b", "3\u5E74B\u7D44\u91D1\u516B\u5148\u751F")]
        [DataRow("-with-SUPER-MONKEYS-pc58ag80a8qai00g7n9n", "\u5B89\u5BA4\u5948\u7F8E\u6075-with-SUPER-MONKEYS")]
        [DataRow("2-u9tlzr9756bt3uc0v", "\u3072\u3068\u3064\u5C4B\u6839\u306E\u4E0B2")]
        [DataRow("d9juau41awczczp", "\u305D\u306E\u30B9\u30D4\u30FC\u30C9\u3067")]
        public void TryDecode_ExampleOfSpecification_ReturnsLabel(string encodedLabel, string expectedLabel)
        {
            Assert.AreEqual(expectedLabel, Decode(encodedLabel));
            Assert.AreEqual(encodedLabel, ReferencePunycodeEncoder.EncodeLabel(expectedLabel), ignoreCase: true);
        }

        [TestMethod]
        [DataRow("m\u00FCnchen", "mnchen-3ya")]
        [DataRow("\u00FC", "tda")]
        [DataRow("\u98DF\u72EE", "85x722f")]
        [DataRow("\U0001F600", "e28h")]
        [DataRow("a-b\u00FC", "a-b-joa")]
        [DataRow("abc", "abc-")]
        //The examples of RFC 3492, section 7.1, the case of the ASCII characters is kept
        [DataRow("Pro\u010Dprost\u011Bnemluv\u00ED\u010Desky", "Proprostnemluvesky-uyb24dma41a")]
        [DataRow("\u306A\u305C\u307F\u3093\u306A\u65E5\u672C\u8A9E\u3092\u8A71\u3057\u3066\u304F\u308C\u306A\u3044\u306E\u304B", "n8jok5ay5dzabd5bym9f0cm5685rrjetr6pdxa")]
        [DataRow("3\u5E74B\u7D44\u91D1\u516B\u5148\u751F", "3B-ww4c5e180e575a65lsy2b")]
        [DataRow("\u5B89\u5BA4\u5948\u7F8E\u6075-with-SUPER-MONKEYS", "-with-SUPER-MONKEYS-pc58ag80a8qai00g7n9n")]
        public void Encode_Label_ReturnsEncodedLabel(string label, string expectedEncodedLabel)
        {
            Assert.AreEqual(expectedEncodedLabel, Punycode.Encode(label));
        }

        [TestMethod]
        public void Encode_RandomLabel_IsSameAsReferenceAndCanBeDecoded()
        {
            int[][] alphabets =
            [
                [.. "abcdefghijklmnopqrstuvwxyz0123456789-"],
                [.. "äöüßéèêñçåøæ"],
                [.. "абвгдежзийклмнопрстуфхцчшщъыьэюя"],
                [.. "公司食狮中文网络香港台湾新加坡"],
                [0x1F600, 0x1F4A9, 0x10330, 0x20000, 0x2FA1D, 0xE0100, 0x10FFFF],
            ];

            var random = new Random(20261209);
            var failures = new List<string>();

            for (var i = 0; i < 20000; i++)
            {
                var builder = new StringBuilder();
                var length = random.Next(1, 64);

                for (var j = 0; j < length; j++)
                {
                    var alphabet = alphabets[random.Next(alphabets.Length)];
                    builder.Append(char.ConvertFromUtf32(alphabet[random.Next(alphabet.Length)]));
                }

                var label = builder.ToString();
                var encodedLabel = Punycode.Encode(label);

                if (encodedLabel != ReferencePunycodeEncoder.EncodeLabel(label) || Decode(encodedLabel) != label)
                {
                    failures.Add($"{UnicodeTestData.Describe(label)} is encoded {encodedLabel}");
                }
            }

            Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.GetRange(0, Math.Min(20, failures.Count))));
        }

        [TestMethod]
        //A character that is not a digit of punycode
        [DataRow("tda!")]
        [DataRow("t_a")]
        [DataRow("td\u00E4")]
        //A character outside of ASCII in front of the delimiter
        [DataRow("\u00E4-tda")]
        //The last digit of a number is missing
        [DataRow("0")]
        [DataRow("zz")]
        [DataRow("mnchen-3y")]
        [DataRow("99999")]
        //A hyphen is the delimiter only behind at least one character
        [DataRow("-tda")]
        //The code point is larger than the last code point of Unicode
        [DataRow("999999a")]
        //A number that is too large for an integer
        [DataRow("99999999999999999999a")]
        //A surrogate is not a character
        [DataRow("a-rc4g")]
        public void TryDecode_InvalidLabel_ReturnsFalse(string encodedLabel)
        {
            Assert.IsNull(Decode(encodedLabel));
        }

        [TestMethod]
        public void TryDecode_Surrogate_ReturnsFalse()
        {
            //The encoder of the test accepts a surrogate without its partner
            foreach (var surrogate in new[] { '\uD800', '\uDBFF', '\uDC00', '\uDFFF' })
            {
                var encodedLabel = ReferencePunycodeEncoder.EncodeLabel($"a{surrogate}");

                Assert.IsNull(Decode(encodedLabel), $"U+{(int)surrogate:X4} {encodedLabel}");
            }

            Assert.AreEqual("a\uD7FF", Decode(ReferencePunycodeEncoder.EncodeLabel("a\uD7FF")));
            Assert.AreEqual("a\uE000", Decode(ReferencePunycodeEncoder.EncodeLabel("a\uE000")));
        }

        [TestMethod]
        public void TryDecode_LastCodePoint_ReturnsLabel()
        {
            var label = char.ConvertFromUtf32(0x10FFFF);

            Assert.AreEqual(label, Decode(ReferencePunycodeEncoder.EncodeLabel(label)));
        }

        [TestMethod]
        public void TryDecode_LongLabel_ReturnsLabel()
        {
            //Longer than the buffer on the stack
            var label = new StringBuilder().Insert(0, "a\u00E4\U0001F600", 400).ToString();

            Assert.AreEqual(label, Decode(ReferencePunycodeEncoder.EncodeLabel(label)));
        }

        [TestMethod]
        public void TryDecode_RandomLabel_ReturnsLabel()
        {
            //Characters of scripts with code points that are close together and far apart
            int[][] alphabets =
            [
                [.. "abcdefghijklmnopqrstuvwxyz0123456789-"],
                [.. "äöüßéèêñçåøæ"],
                [.. "абвгдежзийклмнопрстуфхцчшщъыьэюя"],
                [.. "אבגדהוזחטיךכלםמןנסעףפץצקרשת"],
                [.. "公司食狮中文网络香港台湾新加坡"],
                [0x1F600, 0x1F4A9, 0x10330, 0x20000, 0x2FA1D, 0xE0100, 0x10FFFF],
            ];

            var random = new Random(20260704);
            var failures = new List<string>();

            for (var i = 0; i < 20000; i++)
            {
                var builder = new StringBuilder();
                var length = random.Next(1, 30);
                var alphabetCount = random.Next(1, 4);

                for (var j = 0; j < length; j++)
                {
                    var alphabet = alphabets[random.Next(alphabetCount == 1 ? 1 : 0, alphabets.Length)];
                    if (alphabetCount < 3 && random.Next(3) > 0)
                    {
                        alphabet = alphabets[0];
                    }

                    builder.Append(char.ConvertFromUtf32(alphabet[random.Next(alphabet.Length)]));
                }

                var label = builder.ToString();
                var encodedLabel = ReferencePunycodeEncoder.EncodeLabel(label);
                var decodedLabel = Decode(encodedLabel);

                if (decodedLabel != label)
                {
                    failures.Add($"{UnicodeTestData.Describe(label)} is encoded {encodedLabel} and decoded {UnicodeTestData.Describe(decodedLabel)}");
                }
            }

            Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures.GetRange(0, Math.Min(20, failures.Count))));
        }

        [TestMethod]
        public void TryDecode_RandomText_NeverThrows()
        {
            const string characters = "abcxyzABCXYZ0189--";

            var random = new Random(20260705);

            for (var i = 0; i < 200000; i++)
            {
                var builder = new StringBuilder();
                var length = random.Next(0, 70);

                for (var j = 0; j < length; j++)
                {
                    builder.Append(characters[random.Next(characters.Length)]);
                }

                var encodedLabel = builder.ToString();
                var decodedLabel = Decode(encodedLabel);

                //A decoded label has at most as many characters as its encoded form has digits
                if (decodedLabel != null)
                {
                    Assert.IsLessThanOrEqualTo(encodedLabel.Length, decodedLabel.EnumerateRunes().Count(), encodedLabel);
                }
            }
        }
    }
}
