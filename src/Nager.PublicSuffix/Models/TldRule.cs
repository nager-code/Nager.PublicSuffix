using Nager.PublicSuffix.DomainNormalizers;
using Nager.PublicSuffix.Extensions;
using Nager.PublicSuffix.Unicode;
using System;
using System.Collections.Generic;
using System.Text;

namespace Nager.PublicSuffix.Models
{
    /// <summary>
    /// TldRule
    /// </summary>
    public sealed class TldRule : IEquatable<TldRule>
    {
        /// <summary>
        /// Name
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// Type
        /// </summary>
        public TldRuleType Type { get; }

        /// <summary>
        /// LabelCount
        /// </summary>
        public int LabelCount { get; }

        /// <summary>
        /// Division
        /// </summary>
        public TldRuleDivision Division { get; }

        /// <summary>
        /// TldRule
        /// </summary>
        /// <remarks>
        /// A wildcard is only valid as the complete left-most label (<c>*.foo</c>),
        /// <c>bar.*.foo</c>, <c>*.*.foo</c> and <c>*bar.foo</c> are not valid rules of the Public Suffix List.
        /// An exception rule excepts a domain from a wildcard rule (<c>!www.ck</c> for <c>*.ck</c>), it has at least two labels and no wildcard.
        /// A rule is not longer than a domain (253 characters, the exclamation mark of an exception rule is not counted).
        /// <para>
        /// The rule is converted to the canonical form of a domain with the mapping of IDNA (UTS #46), the same mapping as for a domain:
        /// a label in punycode is decoded (<c>xn--55qx5d.cn</c> becomes <c>公司.cn</c>), upper case becomes lower case,
        /// a character like a fullwidth letter is replaced and a letter with a combining mark becomes the composed letter (normalization form C).
        /// <see cref="Name"/> contains this form, a rule in another notation matches the same domains.
        /// </para>
        /// </remarks>
        /// <param name="ruleData"></param>
        /// <param name="division"></param>
        /// <exception cref="ArgumentException">The rule is empty</exception>
        /// <exception cref="FormatException">
        /// The rule contains an empty label, an invalid character or a wildcard that is not valid,
        /// it is longer than 253 characters or it is an exception rule with only one label or with a wildcard,
        /// or a label contains invalid punycode or a character that IDNA does not allow
        /// </exception>
        public TldRule(string ruleData, TldRuleDivision division = TldRuleDivision.Unknown)
        {
            if (string.IsNullOrEmpty(ruleData))
            {
                throw new ArgumentException("RuleData is empty");
            }

            this.Division = division;

            //The exception marker is not part of the left-most label, "!" and "!.com" have an empty label
            var isExceptionRule = ruleData[0] == '!';

            //A rule that is longer than a domain never matches, such data is not a public suffix list
            var ruleLength = isExceptionRule ? ruleData.Length - 1 : ruleData.Length;
            if (ruleLength > DomainNormalizerHelper.MaximumDomainLength)
            {
                throw new FormatException($"Rule is longer than {DomainNormalizerHelper.MaximumDomainLength} characters");
            }

            var labelCount = 0;
            var labelStart = isExceptionRule ? 1 : 0;
            for (var i = labelStart; i <= ruleData.Length; i++)
            {
                if (i < ruleData.Length && ruleData[i] != '.')
                {
                    continue;
                }

                ValidateLabel(ruleData, labelStart, i, isLeftMostLabel: labelCount == 0, isExceptionRule);

                labelCount++;
                labelStart = i + 1;
            }

            if (isExceptionRule)
            {
                var name = NormalizeName(ruleData.Substring(1), isWildcardRule: false, ref labelCount);

                //The public suffix of an exception rule is the rule without its left-most label, it must not be empty
                if (labelCount < 2)
                {
                    throw new FormatException("Exception rule requires at least two labels");
                }

                this.Type = TldRuleType.WildcardException;
                this.Name = name;
                this.LabelCount = labelCount - 1; //Left-most label is removed for Wildcard Exceptions
            }
            else if (ruleData[0] == '*')
            {
                //The wildcard is only valid as complete left-most label
                this.Type = TldRuleType.Wildcard;
                this.Name = NormalizeName(ruleData, isWildcardRule: true, ref labelCount);
                this.LabelCount = labelCount;
            }
            else
            {
                this.Type = TldRuleType.Normal;
                this.Name = NormalizeName(ruleData, isWildcardRule: false, ref labelCount);
                this.LabelCount = labelCount;
            }
        }

        /// <summary>
        /// Converts the name of the rule to the canonical form of a domain, the labels of a domain are compared in this form
        /// </summary>
        /// <param name="name">The validated rule without the exception marker</param>
        /// <param name="isWildcardRule">The left-most label is the wildcard</param>
        /// <param name="labelCount">The number of labels, a label separator of IDNA (<c>。</c>, <c>．</c> and <c>｡</c>) becomes a full stop</param>
        /// <returns>The name in the canonical form, the labels in Unicode</returns>
        private static string NormalizeName(string name, bool isWildcardRule, ref int labelCount)
        {
            //Nearly all rules of the list are already canonical, such a rule is not split into labels
            if (IsCanonicalAscii(name))
            {
                return name;
            }

            var suffix = isWildcardRule ? name.Substring(2) : name;

            if (!DomainNormalizerHelper.TryMapDomain(suffix, out var mappedSuffix, out var labels))
            {
                throw new FormatException("Rule contains invalid punycode or a character that IDNA does not allow");
            }

            //An ignored character like a soft hyphen is removed, a label can become empty
            foreach (var label in labels)
            {
                if (label.Length == 0)
                {
                    throw new FormatException("Rule contains empty part");
                }
            }

            labelCount = isWildcardRule ? labels.Count + 1 : labels.Count;

            //The mapped suffix keeps a label in punycode, the rule contains the label in Unicode like the labels of a domain
            var normalizedSuffix = mappedSuffix.IndexOf(Punycode.Prefix, StringComparison.Ordinal) < 0
                ? mappedSuffix
                : JoinInReverseOrder(labels);

            return isWildcardRule ? "*." + normalizedSuffix : normalizedSuffix;
        }

        /// <summary>
        /// Checks if the name contains only ASCII characters, no upper case and no label in punycode
        /// </summary>
        private static bool IsCanonicalAscii(string name)
        {
            foreach (var character in name)
            {
                if (character >= 0x80 || (character >= 'A' && character <= 'Z'))
                {
                    return false;
                }
            }

            return name.IndexOf(Punycode.Prefix, StringComparison.Ordinal) < 0;
        }

        private static string JoinInReverseOrder(List<string> labels)
        {
            var builder = new StringBuilder();

            for (var i = labels.Count - 1; i >= 0; i--)
            {
                builder.Append(labels[i]);

                if (i > 0)
                {
                    builder.Append('.');
                }
            }

            return builder.ToString();
        }

        /// <summary>
        /// Validates the label between <paramref name="start"/> (inclusive) and <paramref name="end"/> (exclusive)
        /// without allocating a string for it
        /// </summary>
        private static void ValidateLabel(string ruleData, int start, int end, bool isLeftMostLabel, bool isExceptionRule)
        {
            //A label that consists only of whitespace is empty, every other whitespace is an invalid character
            var isEmpty = true;
            for (var i = start; i < end; i++)
            {
                if (!char.IsWhiteSpace(ruleData[i]))
                {
                    isEmpty = false;
                    break;
                }
            }

            if (isEmpty)
            {
                throw new FormatException("Rule contains empty part");
            }

            var length = end - start;

            var containsWildcard = false;
            for (var i = start; i < end; i++)
            {
                var character = ruleData[i];
                if (character == '*')
                {
                    containsWildcard = true;
                    continue;
                }

                //Characters like < or { show that the data is not a Public Suffix List, for example a html page
                if (!character.IsValidLabelCharacter())
                {
                    throw new FormatException($"Rule contains invalid character '{character}'");
                }
            }

            if (!containsWildcard)
            {
                return;
            }

            //A wildcard must replace a complete label
            if (length > 1)
            {
                throw new FormatException("Wildcard syntax not correct");
            }

            if (!isLeftMostLabel)
            {
                throw new FormatException("Wildcard is only allowed as left-most label");
            }

            //An exception rule names the domain that is excepted from a wildcard rule
            if (isExceptionRule)
            {
                throw new FormatException("Exception rule must not contain a wildcard");
            }
        }

        /// <summary>
        /// The rule as it is written in the list, an exception rule with the exclamation mark (<c>!www.ck</c>)
        /// </summary>
        /// <remarks><c>new TldRule(rule.ToString())</c> creates the same rule.</remarks>
        public override string ToString()
        {
            if (this.Type == TldRuleType.WildcardException)
            {
                return $"!{this.Name}";
            }

            return this.Name;
        }

        /// <inheritdoc />
        public bool Equals(TldRule? other)
        {
            if (other is null)
            {
                return false;
            }

            //The exception rule !www.ck has the same name as a rule www.ck but is not the same rule
            return this.Name == other.Name && this.Type == other.Type;
        }

        /// <inheritdoc />
        public override bool Equals(object? obj)
        {
            //The class is sealed, a derived type with other values cannot exist
            return obj is TldRule tldRule && this.Equals(tldRule);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            //The constructor always sets the name
            return this.Name.GetHashCode();
        }
    }
}
