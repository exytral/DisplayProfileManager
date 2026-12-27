using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace DisplayProfileManager.SourceStyle
{
    internal static partial class NativeStyle
    {
        public static IEnumerable<StyleFinding> Check(string file, string text)
        {
            text = text.Replace("\r\n", "\n", StringComparison.Ordinal);
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (TrailingBrace().IsMatch(line) && !line.Contains("](", StringComparison.Ordinal))
                {
                    yield return new StyleFinding(file, i + 1, "brace-line", "put this opening brace on its own line");
                }

                if (!line.StartsWith("//", StringComparison.Ordinal)) continue;

                if (line.EndsWith('.') || SentenceBreak().IsMatch(line))
                {
                    yield return new StyleFinding(file, i + 1, "comment-text", "say this in one sentence without periods");
                }

                if (i > 0 && lines[i - 1].Trim().StartsWith("//", StringComparison.Ordinal))
                {
                    yield return new StyleFinding(file, i + 1, "comment-text", "keep one comment line for one reason");
                }
            }

            foreach ((int line, int column) in MisplacedOperands(text))
            {
                yield return new StyleFinding(
                    file,
                    line,
                    "operator-wrap",
                    $"end the line above with the operator and start this operand in column {column + 1}, under the first one");
            }
        }

        private static IEnumerable<(int Line, int Column)> MisplacedOperands(string text)
        {
            var starts = new Stack<int>([-1]);
            var headers = new Stack<bool>();
            string previous = string.Empty;
            string beforePrevious = string.Empty;
            int previousLine = 1;
            int line = 1;
            int lineStart = 0;
            int counted = 0;
            foreach (Match token in Tokens().Matches(text))
            {
                for (; counted < token.Index; counted++)
                {
                    if (text[counted] != '\n') continue;

                    line++;
                    lineStart = counted + 1;
                }

                string value = token.Value;
                if (value.StartsWith("//", StringComparison.Ordinal) || value.StartsWith("/*", StringComparison.Ordinal)) continue;

                int column = token.Index - lineStart;
                bool wrapped = line != previousLine;
                if (starts.Peek() < 0)
                {
                    starts.Pop();
                    starts.Push(column);
                }
                else if (wrapped && value is "&&" or "||" || (wrapped && previous is "&&" or "||" && column != starts.Peek()))
                {
                    yield return (line, starts.Peek());
                }

                if (value is "(" or "{" or "[")
                {
                    starts.Push(-1);
                    headers.Push(value == "(" && (previous is "if" or "while" or "for" or "switch" || (previous == "constexpr" && beforePrevious == "if")));
                }
                else if (value is ")" or "}" or "]" && starts.Count > 1)
                {
                    starts.Pop();
                    if (headers.Pop() || value == "}")
                        Restart(starts);
                }
                else if (value is ";" or "," or "=" or "?" or ":" or "return" or "throw" or "else" or "do")
                {
                    Restart(starts);
                }

                for (int end = token.Index + token.Length; counted < end; counted++)
                {
                    if (text[counted] != '\n') continue;

                    line++;
                    lineStart = counted + 1;
                }

                beforePrevious = previous;
                previous = value;
                previousLine = line;
            }
        }

        private static void Restart(Stack<int> starts)
        {
            starts.Pop();
            starts.Push(-1);
        }

        [GeneratedRegex(@"^(?!//)(?:\}?\s*(?:else|do|try)|(?:typedef\s+)?(?:namespace|struct|class|enum|union|extern)\b[^=(]*|.*\)(?:\s*(?:const|noexcept|override))*)\s*\{$")]
        private static partial Regex TrailingBrace();

        [GeneratedRegex(@"\w[.!?]\s+[A-Z]")]
        private static partial Regex SentenceBreak();

        [GeneratedRegex("""//[^\n]*|/\*[\s\S]*?\*/|\w*R"([^\s()\\]*)\([\s\S]*?\)\1"|"(?:\\.|[^"\\\n])*"|'(?:\\.|[^'\\\n])*'|\d[\w.]*(?:'\w+)*|[A-Za-z_]\w*<(?:[^<>;(){}&|]|&(?!&)|\([^()]*\)|(?<open><)|(?<-open>>))*(?(open)(?!))>|&&|\|\||::|[=!<>]=|\w+|\S""")]
        private static partial Regex Tokens();
    }
}
