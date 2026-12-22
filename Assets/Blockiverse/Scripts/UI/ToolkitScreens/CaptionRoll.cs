using System;
using System.Collections.Generic;
using System.Globalization;

namespace Blockiverse.UI
{
    // Build each two-line window once, on a new utterance. A roll keeps the last
    // visible row, giving the reader context without allocating during playback.
    public sealed class CaptionRoll
    {
        public const int Columns = 32;
        readonly List<string> windows = new();
        readonly List<float> ends = new();

        public CaptionRoll(string speaker, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            var source = (string.IsNullOrEmpty(speaker) ? "" : speaker + " · ") + text.Trim();
            var lines = new List<string>();
            string line = "";
            int used = 0;
            foreach (var part in source.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
            {
                int[] starts = StringInfo.ParseCombiningCharacters(part);
                if (used > 0 && used + 1 + starts.Length > Columns)
                {
                    lines.Add(line);
                    used = 0;
                    line = "";
                }
                int offset = 0;
                while (starts.Length - offset > Columns)
                {
                    int first = starts[offset];
                    offset += Columns;
                    lines.Add(part.Substring(first, starts[offset] - first));
                }
                if (used > 0) { line += " "; used++; }
                line += part.Substring(starts[offset]);
                used += starts.Length - offset;
            }
            if (used > 0) lines.Add(line);
            if (lines.Count == 1)
            {
                windows.Add(lines[0]);
                ends.Add(1f);
                return;
            }
            int cursor = 0;
            for (int i = 0; i + 1 < lines.Count; ++i)
            {
                windows.Add(lines[i] + "\n" + lines[i + 1]);
                cursor += lines[i].Length + 1;
                ends.Add((float)cursor / source.Length);
            }
        }

        public string At(float progress)
        {
            if (windows.Count == 0) return string.Empty;
            int row = 0;
            while (row + 1 < windows.Count && progress >= ends[row]) row++;
            return windows[row];
        }
    }
}
