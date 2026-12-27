using System.Collections.Generic;
using System.Linq;

namespace DisplayProfileManager.SourceStyle
{
    internal static class XamlStyle
    {
        public static IEnumerable<StyleFinding> Check(string file, string text)
        {
            return Edits(text).Select(e => new StyleFinding(
                file,
                StyleRunner.LineOf(text, e.Start),
                "xaml-align",
                "line this attribute up with the first attribute of its element")).ToList();
        }

        public static string Fix(string text) => StyleRunner.Apply(text, Edits(text));

        private static IEnumerable<StyleEdit> Edits(string text)
        {
            int i = 0;
            while (i < text.Length)
            {
                if (Starts(text, i, "<!--"))
                {
                    i = End(text, i, "-->");
                    continue;
                }

                if (Starts(text, i, "<![CDATA["))
                {
                    i = End(text, i, "]]>");
                    continue;
                }

                if (text[i] != '<' || i + 1 >= text.Length || text[i + 1] is '/' or '?' or '!')
                {
                    i++;
                    continue;
                }

                int position = i + 1;
                while (position < text.Length && !char.IsWhiteSpace(text[position]) && text[position] is not '>' and not '/')
                    position++;

                int column = -1;
                int lineStart = text.LastIndexOf('\n', i) + 1;
                while (position < text.Length && text[position] != '>' && !Starts(text, position, "/>"))
                {
                    char c = text[position];
                    if (c == '"' || c == '\'')
                    {
                        int close = text.IndexOf(c, position + 1);
                        position = close < 0 ? text.Length : close + 1;
                        continue;
                    }

                    if (c == '\n')
                    {
                        lineStart = position + 1;
                        position++;
                        continue;
                    }

                    if (char.IsWhiteSpace(c))
                    {
                        position++;
                        continue;
                    }

                    int indentEnd = position;
                    bool firstOnLine = text[lineStart..indentEnd].All(ch => ch == ' ' || ch == '\t');
                    if (column < 0)
                    {
                        column = position - lineStart;
                    }
                    else if (firstOnLine && position - lineStart != column)
                    {
                        yield return new StyleEdit(lineStart, position - lineStart, new string(' ', column));
                    }

                    while (position < text.Length &&
                           !char.IsWhiteSpace(text[position]) &&
                           text[position] is not '"' and not '\'' and not '>' &&
                           !Starts(text, position, "/>"))
                        position++;
                }

                i = position + 1;
            }
        }

        private static bool Starts(string text, int index, string value) => string.CompareOrdinal(text, index, value, 0, value.Length) == 0;

        private static int End(string text, int index, string terminator)
        {
            int end = text.IndexOf(terminator, index + 1, System.StringComparison.Ordinal);
            return end < 0 ? text.Length : end + terminator.Length;
        }
    }
}
