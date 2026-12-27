using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace DisplayProfileManager.SourceStyle
{
    internal static partial class SerialComma
    {
        private static readonly string[] _releaseLists = ["CHANGELOG.md", "RELEASE-NOTES.md"];

        public static IEnumerable<StyleFinding> Check(string file, string text)
        {
            if (!Spelling.Covers(file)) yield break;

            // Published release text keeps its wording
            int end = _releaseLists.Contains(file, StringComparer.OrdinalIgnoreCase) && ReleaseHeading().Matches(text) is { Count: > 1 } headings
                ? headings[1].Index
                : text.Length;
            foreach ((int start, int length, string prose) in Spelling.ProseText(file, text))
            {
                foreach (Match list in List().Matches(prose[..Math.Clamp(end - start, 0, length)]))
                {
                    if (!IsList(list, prose)) continue;

                    yield return new StyleFinding(
                        file,
                        StyleRunner.LineOf(text, start + list.Groups["join"].Index),
                        "serial-comma",
                        $"add a comma before '{list.Groups["join"].Value} {text.Substring(start + list.Groups["last"].Index, list.Groups["last"].Length)}', or reword this if it is not a list");
                }
            }
        }

        private static bool IsList(Match list, string prose)
        {
            string middle = list.Groups["middle"].Value;
            return middle.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 5 &&
                   !ClauseStart().IsMatch(list.Groups["first"].Value.TrimStart(' ', '\t', '-', '*', '>', '/', '#', '|')) &&
                   !NotAnItem().IsMatch(middle) &&
                   list.Groups["last"].Value is not ("more" or "less" or "new") &&
                   !LongerList().IsMatch(prose.AsSpan(list.Index + list.Length));
        }

        [GeneratedRegex(@"(?<first>[^,;:.()|!?—–\r\n]+), (?<middle>[^,;:.()|!?—–\r\n]+?) (?<join>and|or) (?<last>[^\s,;:.()|]+)")]
        private static partial Regex List();

        [GeneratedRegex(@"^(?:(?:and|or|but) )?(?:if|when|while|after|before|with|within|without|for|in|on|at|as|because|since|once|unless|although|though|to|by|from|under|during|until|otherwise|however|instead|previously|then|here|also|where)\b|^(?:(?:and|or|but) )?\d", RegexOptions.IgnoreCase)]
        private static partial Regex ClauseStart();

        [GeneratedRegex(@"^(?:not|never|only|but|so|which|that|who|including|such|then|or|and|as|with|without|because|since|while|where|when|if|unless|it|they|you|this|these|there|even|still|after|before|each|do|suitable|\d+ on|\w+ing \S+ \S+|\w+ed (?:in|by|for|with|from|to|at|on))\b|\b(?:is|are|was|were|has|have|can|must|with)\b", RegexOptions.IgnoreCase)]
        private static partial Regex NotAnItem();

        [GeneratedRegex(@"^(?: [^\s,;:.()|!?—–]+){0,3}, (?:[^;:.()|!?—–\r\n]*[ ,])?(?:and|or) ")]
        private static partial Regex LongerList();

        [GeneratedRegex(@"(?m)^## \[?\d+\.\d+")]
        private static partial Regex ReleaseHeading();
    }
}
