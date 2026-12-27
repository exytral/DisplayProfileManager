using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace DisplayProfileManager.SourceStyle
{
    internal static partial class AppName
    {
        public static IEnumerable<StyleFinding> Check(string file, string text)
        {
            if (file.Equals(StyleRunner.RuleSamples, StringComparison.OrdinalIgnoreCase))
            {
                return [];
            }

            // Markdown code quotes names as they are
            bool isMarkdown = MarkdownStyle.Covers(file);
            string prose = isMarkdown ? MarkdownCode().Replace(text, m => NotLineBreak().Replace(m.Value, " ")) : text;
            return (isMarkdown ? ShortName() : ShortNameInSource())
                .Matches(prose)
                .Select(m => new StyleFinding(file, StyleRunner.LineOf(text, m.Index), "app-name", "write the application's full name"));
        }

        [GeneratedRegex(@"\b[D]PM\b(?!\s+(?:(?:Theme|Shortcut)\s+)?Builder)")]
        private static partial Regex ShortName();

        [GeneratedRegex(@"(?<![\w.\\/-])[D]PM(?![\w\\/]|\.\w|-(?![a-z])|\s+(?:(?:Theme|Shortcut)\s+)?Builder)")]
        private static partial Regex ShortNameInSource();

        [GeneratedRegex(@"(?ms)^[ \t]*(```|~~~).*?^[ \t]*\1[^\n]*|`[^`\n]+`|\]\([^)\n]*\)")]
        private static partial Regex MarkdownCode();

        [GeneratedRegex(@"[^\r\n]")]
        private static partial Regex NotLineBreak();
    }
}
