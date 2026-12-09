using System.Text;

namespace Nager.PublicSuffix.Unicode
{
    /// <summary>
    /// Access to the mapping table of UTS #46 (<see cref="IdnaData"/>)
    /// </summary>
    internal static class IdnaTable
    {
        /// <summary>The code point is valid and stays unchanged</summary>
        public const int Valid = 0;

        /// <summary>The code point is valid, IDNA2003 has mapped it (ß, ς, zero width joiner and non-joiner)</summary>
        public const int Deviation = 1;

        /// <summary>The code point is replaced by its mapping</summary>
        public const int Mapped = 2;

        /// <summary>The code point is removed</summary>
        public const int Ignored = 3;

        /// <summary>The code point is not allowed in a domain</summary>
        public const int Disallowed = 4;

        /// <summary>
        /// Gets the value of the code point in the table, the other methods read the properties out of it
        /// </summary>
        /// <param name="codePoint"></param>
        public static int GetValue(int codePoint)
        {
            return IdnaData.RangeValues[UnicodeTable.FindRange(IdnaData.RangeStarts, codePoint)];
        }

        /// <summary>
        /// Gets the status of UTS #46
        /// </summary>
        /// <param name="value">The value of the code point</param>
        public static int GetStatus(int value)
        {
            return value & 0x7;
        }

        /// <summary>
        /// Checks if the code point can be part of a label without a change
        /// </summary>
        /// <param name="value">The value of the code point</param>
        public static bool IsValid(int value)
        {
            return (value & 0x7) <= Deviation;
        }

        /// <summary>
        /// Gets the bidi class, only available for a valid code point
        /// </summary>
        /// <param name="value">The value of the code point</param>
        public static BidiClass GetBidiClass(int value)
        {
            return (BidiClass)((value >> 3) & 0xF);
        }

        /// <summary>
        /// Gets the joining type, only available for a valid code point
        /// </summary>
        /// <param name="value">The value of the code point</param>
        public static JoiningType GetJoiningType(int value)
        {
            return (JoiningType)((value >> 7) & 0x7);
        }

        /// <summary>
        /// Checks if the code point is a combining mark, only available for a valid code point
        /// </summary>
        /// <param name="value">The value of the code point</param>
        public static bool IsMark(int value)
        {
            return (value & 0x400) != 0;
        }

        /// <summary>
        /// Appends the mapping of a code point with the status <see cref="Mapped"/>
        /// </summary>
        /// <param name="value">The value of the code point</param>
        /// <param name="target"></param>
        public static void AppendMapping(int value, StringBuilder target)
        {
            var mappingIndex = value >> 3;
            var offset = IdnaData.MappingOffsets[mappingIndex];

            target.Append(IdnaData.MappingPool, offset, IdnaData.MappingOffsets[mappingIndex + 1] - offset);
        }
    }
}
