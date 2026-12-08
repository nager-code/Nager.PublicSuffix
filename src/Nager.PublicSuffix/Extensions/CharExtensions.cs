namespace Nager.PublicSuffix.Extensions
{
    /// <summary>
    /// Char Extensions
    /// </summary>
    internal static class CharExtensions
    {
        /// <summary>
        /// Checks if the character is valid in the label of a domain or of a rule
        /// </summary>
        /// <remarks>
        /// A label consists of letters, digits, hyphens and underscores, all characters outside of ASCII are accepted (IDN)
        /// except whitespace and control characters.
        /// </remarks>
        /// <param name="character"></param>
        /// <returns>True if the character is valid</returns>
        public static bool IsValidLabelCharacter(this char character)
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
    }
}
