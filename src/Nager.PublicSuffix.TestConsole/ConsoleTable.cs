namespace Nager.PublicSuffix.TestConsole
{
    /// <summary>
    /// A table with aligned columns for the console
    /// </summary>
    internal sealed class ConsoleTable
    {
        private const string ColumnSeparator = "  ";

        private readonly string[] _headers;
        private readonly List<object?[]> _rows = [];

        /// <summary>
        /// Creates a table
        /// </summary>
        /// <param name="headers">The headers of the columns</param>
        public ConsoleTable(params string[] headers)
        {
            this._headers = headers;
        }

        /// <summary>
        /// Adds a row
        /// </summary>
        /// <param name="values">One value per column, null is shown as <c>-</c> and a <see cref="bool"/> as a green yes or a red no</param>
        public void AddRow(params object?[] values)
        {
            if (values.Length != this._headers.Length)
            {
                throw new ArgumentException($"The table has {this._headers.Length} columns, the row has {values.Length} values", nameof(values));
            }

            this._rows.Add(values);
        }

        /// <summary>
        /// Writes the title and the table to the console
        /// </summary>
        /// <param name="title">The title above the table</param>
        public void Write(string title)
        {
            var widths = this._headers
                .Select((header, column) => this._rows.Select(row => Format(row[column]).Length).Append(header.Length).Max())
                .ToArray();

            Console.WriteLine();
            WriteColored(title, ConsoleColor.Cyan);
            Console.WriteLine();
            Console.WriteLine();

            WriteRow(this._headers, widths);
            WriteRow(widths.Select(width => new string('-', width)).ToArray(), widths);

            foreach (var row in this._rows)
            {
                WriteRow(row, widths);
            }
        }

        private static void WriteRow(object?[] values, int[] widths)
        {
            for (var column = 0; column < values.Length; column++)
            {
                var text = Format(values[column]);

                // No trailing spaces after the last column
                if (column < values.Length - 1)
                {
                    text = text.PadRight(widths[column]) + ColumnSeparator;
                }

                if (values[column] is bool isSuccessful)
                {
                    WriteColored(text, isSuccessful ? ConsoleColor.Green : ConsoleColor.Red);
                    continue;
                }

                Console.Write(text);
            }

            Console.WriteLine();
        }

        private static void WriteColored(string text, ConsoleColor color)
        {
            Console.ForegroundColor = color;
            Console.Write(text);
            Console.ResetColor();
        }

        private static string Format(object? value)
        {
            return value switch
            {
                null => "-",
                bool isSuccessful => isSuccessful ? "yes" : "no",
                _ => value.ToString() ?? string.Empty,
            };
        }
    }
}
