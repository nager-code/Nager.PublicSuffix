using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Nager.PublicSuffix.UnitTest.Helpers
{
    /// <summary>
    /// The encoding procedure of punycode (RFC 3492, section 6.3), written down as in the specification.
    /// The library only decodes, the tests encode with this class.
    /// </summary>
    internal static class ReferencePunycodeEncoder
    {
        /// <summary>
        /// Encodes all labels of the domain that contain a character outside of ASCII (<c>münchen.de</c> becomes <c>xn--mnchen-3ya.de</c>)
        /// </summary>
        public static string EncodeDomain(string domain)
        {
            return string.Join(".", domain.Split('.').Select(label => label.All(x => x < 0x80) ? label : $"xn--{EncodeLabel(label)}"));
        }

        /// <summary>
        /// Encodes a label, the result has no prefix. A surrogate without its partner is encoded like a character.
        /// </summary>
        public static string EncodeLabel(string label)
        {
            var codePoints = new List<int>();
            for (var i = 0; i < label.Length; i++)
            {
                if (char.IsSurrogatePair(label, i))
                {
                    codePoints.Add(char.ConvertToUtf32(label, i));
                    i++;
                    continue;
                }

                codePoints.Add(label[i]);
            }

            var output = new StringBuilder();
            foreach (var codePoint in codePoints.Where(x => x < 0x80))
            {
                output.Append((char)codePoint);
            }

            var basicCount = output.Length;
            var handledCount = basicCount;
            if (basicCount > 0)
            {
                output.Append('-');
            }

            var n = 0x80;
            long delta = 0;
            var bias = 72;

            while (handledCount < codePoints.Count)
            {
                var m = codePoints.Where(x => x >= n).Min();
                delta += (long)(m - n) * (handledCount + 1);
                n = m;

                foreach (var codePoint in codePoints)
                {
                    if (codePoint < n)
                    {
                        delta++;
                    }

                    if (codePoint != n)
                    {
                        continue;
                    }

                    var q = delta;
                    for (var k = 36; ; k += 36)
                    {
                        var t = k <= bias ? 1 : k >= bias + 26 ? 26 : k - bias;
                        if (q < t)
                        {
                            break;
                        }

                        output.Append(EncodeDigit((int)(t + ((q - t) % (36 - t)))));
                        q = (q - t) / (36 - t);
                    }

                    output.Append(EncodeDigit((int)q));
                    bias = Adapt(delta, handledCount + 1, handledCount == basicCount);
                    delta = 0;
                    handledCount++;
                }

                delta++;
                n++;
            }

            return output.ToString();
        }

        private static char EncodeDigit(int digit)
        {
            return (char)(digit < 26 ? 'a' + digit : '0' + digit - 26);
        }

        private static int Adapt(long delta, int codePointCount, bool firstTime)
        {
            delta = firstTime ? delta / 700 : delta / 2;
            delta += delta / codePointCount;

            var k = 0;
            while (delta > (35 * 26) / 2)
            {
                delta /= 35;
                k += 36;
            }

            return (int)(k + ((36 * delta) / (delta + 38)));
        }
    }
}
