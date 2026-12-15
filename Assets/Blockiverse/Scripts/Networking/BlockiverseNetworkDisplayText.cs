using System.Globalization;
using System.Text;

namespace Blockiverse.Networking
{
    // Only for display. Routing, signatures and credentials always use the original values.
    public static class BlockiverseNetworkDisplayText
    {
        public static string SingleLine(string value, int maxLength, char separator = '\0')
        {
            if (string.IsNullOrEmpty(value) || maxLength <= 0)
                return string.Empty;

            var output = new StringBuilder();
            for (int i = 0; i < value.Length && output.Length < maxLength; i++)
            {
                char c = value[i];
                if (c == separator)
                    continue;

                // Keep both UTF-16 units of a scalar or neither. An unmatched
                // surrogate is discarded along with line and direction controls.
                switch (CharUnicodeInfo.GetUnicodeCategory(value, i))
                {
                    case UnicodeCategory.Surrogate:
                    case UnicodeCategory.Control:
                    case UnicodeCategory.Format:
                    case UnicodeCategory.LineSeparator:
                    case UnicodeCategory.ParagraphSeparator:
                        continue;
                }

                if (char.IsHighSurrogate(c))
                {
                    if (output.Length + 1 >= maxLength)
                        break;

                    output.Append(c).Append(value[++i]);
                }
                else if (output.Length != 0 || !char.IsWhiteSpace(c))
                    output.Append(c);
            }

            return output.ToString().TrimEnd();
        }
    }
}
