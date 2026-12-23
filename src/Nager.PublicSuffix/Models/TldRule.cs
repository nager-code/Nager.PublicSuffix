using Nager.PublicSuffix.DomainNormalizers;
using Nager.PublicSuffix.Extensions;
using System;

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
        /// </remarks>
        /// <param name="ruleData"></param>
        /// <param name="division"></param>
        /// <exception cref="ArgumentException">The rule is empty</exception>
        /// <exception cref="FormatException">
        /// The rule contains an empty label, an invalid character or a wildcard that is not valid,
        /// it is longer than 253 characters or it is an exception rule with only one label or with a wildcard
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
                //The public suffix of an exception rule is the rule without its left-most label, it must not be empty
                if (labelCount < 2)
                {
                    throw new FormatException("Exception rule requires at least two labels");
                }

                this.Type = TldRuleType.WildcardException;
                this.Name = ruleData.Substring(1).ToLowerInvariant();
                this.LabelCount = labelCount - 1; //Left-most label is removed for Wildcard Exceptions
            }
            else if (ruleData.IndexOf('*') >= 0)
            {
                this.Type = TldRuleType.Wildcard;
                this.Name = ruleData.ToLowerInvariant();
                this.LabelCount = labelCount;
            }
            else
            {
                this.Type = TldRuleType.Normal;
                this.Name = ruleData.ToLowerInvariant();
                this.LabelCount = labelCount;
            }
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
