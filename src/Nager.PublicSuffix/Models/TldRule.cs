using System;

namespace Nager.PublicSuffix.Models
{
    /// <summary>
    /// TldRule
    /// </summary>
    public class TldRule : IEquatable<TldRule>
    {
        /// <summary>
        /// Name
        /// </summary>
        public string Name { get; private set; }

        /// <summary>
        /// Type
        /// </summary>
        public TldRuleType Type { get; private set; }

        /// <summary>
        /// LabelCount
        /// </summary>
        public int LabelCount { get; private set; }

        /// <summary>
        /// Division
        /// </summary>
        public TldRuleDivision Division { get; private set; }

        /// <summary>
        /// TldRule
        /// </summary>
        /// <remarks>
        /// A wildcard is only valid as the complete left-most label (<c>*.foo</c>),
        /// <c>bar.*.foo</c>, <c>*.*.foo</c> and <c>*bar.foo</c> are not valid rules of the Public Suffix List.
        /// </remarks>
        /// <param name="ruleData"></param>
        /// <param name="division"></param>
        /// <exception cref="ArgumentException">The rule is empty</exception>
        /// <exception cref="FormatException">The rule contains an empty label, an invalid character or a wildcard that is not valid</exception>
        public TldRule(string ruleData, TldRuleDivision division = TldRuleDivision.Unknown)
        {
            if (string.IsNullOrEmpty(ruleData))
            {
                throw new ArgumentException("RuleData is empty");
            }

            this.Division = division;

            var labelCount = 0;
            var labelStart = 0;
            for (var i = 0; i <= ruleData.Length; i++)
            {
                if (i < ruleData.Length && ruleData[i] != '.')
                {
                    continue;
                }

                ValidateLabel(ruleData, labelStart, i, isLeftMostLabel: labelCount == 0);

                labelCount++;
                labelStart = i + 1;
            }

            if (ruleData[0] == '!')
            {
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
        private static void ValidateLabel(string ruleData, int start, int end, bool isLeftMostLabel)
        {
            while (start < end && char.IsWhiteSpace(ruleData[start]))
            {
                start++;
            }

            while (end > start && char.IsWhiteSpace(ruleData[end - 1]))
            {
                end--;
            }

            var length = end - start;
            if (length == 0)
            {
                throw new FormatException("Rule contains empty part");
            }

            var containsWildcard = false;
            for (var i = start; i < end; i++)
            {
                var character = ruleData[i];
                if (character == '*')
                {
                    containsWildcard = true;
                    continue;
                }

                //The exception marker is only valid as first character of the rule
                if (character == '!' && i == 0)
                {
                    continue;
                }

                if (!IsValidLabelCharacter(character))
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
        }

        /// <summary>
        /// A label consists of letters, digits, hyphens and underscores, all characters outside of ASCII are accepted (IDN).
        /// Other characters like <c>&lt;</c> or <c>{</c> show that the data is not a Public Suffix List, for example a html page.
        /// </summary>
        private static bool IsValidLabelCharacter(char character)
        {
            if (character > 127)
            {
                return !char.IsWhiteSpace(character) && !char.IsControl(character);
            }

            return (character >= 'a' && character <= 'z') ||
                (character >= 'A' && character <= 'Z') ||
                (character >= '0' && character <= '9') ||
                character == '-' ||
                character == '_';
        }

        /// <inheritdoc />
        public override string ToString()
        {
            return this.Name;
        }

        /// <inheritdoc />
        public bool Equals(TldRule? other)
        {
            if (other == null)
            {
                return false;
            }

            return this.Name == other.Name;
        }

        /// <inheritdoc />
        public override bool Equals(object? obj)
        {
            if (obj is null)
            {
                return false;
            }

            if (ReferenceEquals(this, obj))
            {
                return true;
            }

            if (obj.GetType() != this.GetType())
            {
                return false;
            }

            return this.Equals((TldRule)obj);
        }

        /// <inheritdoc />
        public override int GetHashCode()
        {
            if (this.Name == null)
            {
                return 0;
            }

            return this.Name.GetHashCode();
        }
    }
}
