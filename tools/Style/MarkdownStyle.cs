using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DisplayProfileManager.SourceStyle
{
    internal static partial class MarkdownStyle
    {
        public static bool Covers(string file) => file.EndsWith(".md", StringComparison.OrdinalIgnoreCase);

        public static IEnumerable<StyleFinding> Check(string file, string text) => Edits(text).Select(e => new StyleFinding(file, StyleRunner.LineOf(text, e.Start), "md-table", "pad the cells so the table's columns line up")).ToList();

        public static string Fix(string text) => StyleRunner.Apply(text, Edits(text));

        private static IEnumerable<StyleEdit> Edits(string text)
        {
            var lines = new List<(int Start, string Line)>();
            int position = 0;
            foreach (string line in text.Split('\n'))
            {
                lines.Add((position, line.TrimEnd('\r')));
                position += line.Length + 1;
            }

            string fence = null;
            for (int i = 0; i < lines.Count; i++)
            {
                string trimmed = lines[i].Line.TrimStart();
                if (fence != null)
                {
                    if (FenceRun(trimmed) is { } close && close[0] == fence[0] && close.Length >= fence.Length && trimmed[close.Length..].Trim().Length == 0)
                        fence = null;

                    continue;
                }

                if (FenceRun(trimmed) is { } open)
                {
                    fence = open;
                    continue;
                }

                if (!IsRow(lines[i].Line) || i + 1 >= lines.Count || !Separator().IsMatch(lines[i + 1].Line)) continue;

                int end = i + 2;
                while (end < lines.Count && IsRow(lines[end].Line))
                    end++;

                // Padding would hide a row with missing cells
                List<string[]> rows = [.. lines.Skip(i).Take(end - i).Select(l => Cells(l.Line))];
                if (rows.All(r => r.Length == rows[0].Length))
                {
                    string indent = lines[i].Line[..(lines[i].Line.Length - trimmed.Length)];
                    int[] widths = [.. Enumerable.Range(0, rows[0].Length).Select(c => Math.Max(3, rows.Where((_, r) => r != 1).Max(r => Width(r[c]))))];
                    for (int r = 0; r < rows.Count; r++)
                    {
                        string wanted = indent +
                                        "| " +
                                        string.Join(
                                            " | ",
                                            rows[r].Select((cell, c) => r == 1 ? Dashes(cell, widths[c]) : cell + new string(' ', widths[c] - Width(cell)))) +
                                        " |";
                        (int start, string line) = lines[i + r];
                        if (line != wanted)
                        {
                            yield return new StyleEdit(start, line.Length, wanted);
                        }
                    }
                }

                i = end - 1;
            }
        }

        private static bool IsRow(string line) => line.TrimStart().StartsWith('|') && line.TrimEnd().Length > 1;

        private static string[] Cells(string line)
        {
            string row = line.Trim();
            row = row[1..];
            if (row.EndsWith('|') && !row.EndsWith("\\|", StringComparison.Ordinal))
                row = row[..^1];

            return [.. Pipe().Split(row).Select(c => c.Trim())];
        }

        private static string Dashes(string cell, int width)
        {
            bool left = cell.StartsWith(':');
            bool right = cell.EndsWith(':');
            return (left ? ":" : "-") + new string('-', width - 2) + (right ? ":" : "-");
        }

        private static string FenceRun(string line)
        {
            if (line.Length < 3 || line[0] is not ('`' or '~'))
            {
                return null;
            }

            int length = 0;
            while (length < line.Length && line[length] == line[0])
                length++;

            return length >= 3 ? line[..length] : null;
        }

        private static int Width(string cell)
        {
            // Emoji take two columns in a monospaced editor
            Rune[] runes = [.. cell.EnumerateRunes()];
            int width = 0;
            for (int i = 0; i < runes.Length; i++)
            {
                Rune rune = runes[i];
                if (rune.Value is 0x200D or (>= 0xFE00 and <= 0xFE0F) ||
                    Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark)
                {
                    continue;
                }

                bool emojiStyle = i + 1 < runes.Length && runes[i + 1].Value == 0xFE0F;
                width += !rune.IsBmp || emojiStyle || IsEmojiPresentation(rune.Value) ? 2 : 1;
            }

            return width;
        }

        private static bool IsEmojiPresentation(int value)
        {
            return value is 0x231A or 0x231B or (>= 0x23E9 and <= 0x23EC) or 0x23F0 or 0x23F3 or 0x25FD or 0x25FE or 0x2614 or 0x2615 or (>= 0x2648 and <= 0x2653) or 0x267F or 0x2693 or 0x26A1 or 0x26AA or 0x26AB or 0x26BD or 0x26BE or 0x26C4 or 0x26C5 or 0x26CE or 0x26D4 or 0x26EA or 0x26F2 or 0x26F3 or 0x26F5 or 0x26FA or 0x26FD or 0x2705 or 0x270A or 0x270B or 0x2728 or 0x274C or 0x274E or (>= 0x2753 and <= 0x2755) or 0x2757 or (>= 0x2795 and <= 0x2797) or 0x27B0 or 0x27BF or 0x2B1B or 0x2B1C or 0x2B50 or 0x2B55;
        }

        [GeneratedRegex(@"^\s*\|?\s*:?-+:?\s*(\|\s*:?-+:?\s*)*\|?\s*$")]
        private static partial Regex Separator();

        [GeneratedRegex(@"(?<!\\)\|")]
        private static partial Regex Pipe();
    }
}
