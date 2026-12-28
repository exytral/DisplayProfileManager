using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace DisplayProfileManager.SourceStyle
{
    internal static partial class ChangelogStyle
    {
        private enum Block
        {
            Text,
            Quote,
            Bullet,
            Section,
            Version,
            Anchor,
            Divider,
            Wrapped,
            Code
        }

        private sealed record Line(int Start, string Text, Block Kind)
        {
            public int End => Start + Text.Length;
        }

        public static bool Covers(string file) => file.Equals("CHANGELOG.md", StringComparison.OrdinalIgnoreCase);

        public static IReadOnlyList<StyleFinding> Check(string file, string text)
        {
            List<Line> lines = Lines(text);
            IEnumerable<(int Position, string Rule, string Message)> found =
            [
                .. LayoutEdits(text, lines).Select(e => (e.Position, "changelog-layout", e.Message)),
                .. Versions(lines),
                .. Entries(lines),
                .. Links(lines)
            ];
            return [.. found.OrderBy(f => f.Position).Select(f => new StyleFinding(file, StyleRunner.LineOf(text, f.Position), f.Rule, f.Message))];
        }

        public static string Fix(string text) => StyleRunner.Apply(text, LayoutEdits(text, Lines(text)).Select(e => e.Edit));

        private static List<Line> Lines(string text)
        {
            var lines = new List<Line>();
            int position = 0;
            string fence = null;
            bool afterBlank = false;
            foreach (string raw in text.Split('\n'))
            {
                string line = raw.TrimEnd();
                if (line.Length > 0)
                {
                    string run = MarkdownStyle.FenceRun(line.TrimStart());
                    bool inEntry = lines.Count > 0 && lines[^1].Kind is Block.Bullet or Block.Wrapped;
                    Block kind = fence != null || run != null ? Block.Code : KindOf(line);
                    if (kind != Block.Code && inEntry && (Indented().IsMatch(line) || (kind == Block.Text && !afterBlank)))
                        kind = Block.Wrapped;

                    if (kind == Block.Version && lines.Count > 0 && AnchorLine().IsMatch(lines[^1].Text))
                        lines[^1] = lines[^1] with { Kind = Block.Anchor };

                    lines.Add(new Line(position, line, kind));
                    if (fence == null)
                        fence = run;
                    else if (run != null && run[0] == fence[0] && run.Length >= fence.Length && line.Trim().Length == run.Length)
                        fence = null;
                }

                afterBlank = line.Length == 0;
                position += raw.Length + 1;
            }

            return lines;
        }

        private static Block KindOf(string line)
        {
            return DividerLine().IsMatch(line) ? Block.Divider
                 : BulletMarker().IsMatch(line) ? Block.Bullet
                 : line.StartsWith("## ", StringComparison.Ordinal) ? Block.Version
                 : line.StartsWith('#') ? Block.Section
                 : line.StartsWith('>') ? Block.Quote
                 : Block.Text;
        }

        private static IEnumerable<(int Position, string Message, StyleEdit Edit)> LayoutEdits(string text, List<Line> lines)
        {
            string newLine = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            foreach ((int Position, string Message, StyleEdit Edit) edit in TestCountEdits(lines))
                yield return edit;

            for (int i = 0; i < lines.Count; i++)
            {
                Line line = lines[i];
                if (i > 0 &&
                    VersionOf(lines[i - 1]) is { } release &&
                    SourceLine().Match(line.Text).Groups["tag"] is { Success: true } tag &&
                    tag.Value != release &&
                    !HeadingDiffers(lines, i - 1))
                {
                    yield return (line.Start, "link to this version's release", new StyleEdit(line.Start + tag.Index, tag.Length, release));
                }

                if (line.Kind == Block.Divider && line.Text != "---")
                {
                    yield return (line.Start, "write the divider as ---", new StyleEdit(line.Start, line.Text.Length, "---"));
                }

                if (line.Kind == Block.Bullet && BulletMarker().Match(line.Text).Groups["mark"] is { Value: not "-" } mark)
                {
                    yield return (line.Start, "start the bullet with -", new StyleEdit(line.Start + mark.Index, 1, "-"));
                }

                if (line.Kind == Block.Anchor &&
                    i + 1 < lines.Count &&
                    VersionOf(lines[i + 1]) is { } next &&
                    line.Text != Anchor(next) &&
                    !HeadingDiffers(lines, i + 1))
                {
                    yield return (line.Start, "match the anchor to its version heading", new StyleEdit(line.Start, line.Text.Length, Anchor(next)));
                }

                if (i == 0 || line.Kind == Block.Wrapped || (line.Kind == Block.Code && lines[i - 1].Kind == Block.Code)) continue;

                Line previous = lines[i - 1];
                string between = text[previous.End..line.Start];
                string anchor = line.Kind == Block.Version && previous.Kind != Block.Anchor && VersionOf(line) is { } version ? Anchor(version) : null;
                bool startsVersion = line.Kind == Block.Anchor || (line.Kind == Block.Version && previous.Kind != Block.Anchor);
                bool needsDivider = startsVersion && previous.Kind != Block.Divider;
                string link = MissingLink(lines, i - 1);
                int blankLines = between.Count(c => c == '\n') - 1;
                int wantedBlankLines = BlankLines(previous.Kind, line.Kind, blankLines);
                string wanted = string.Concat(Enumerable.Repeat(newLine, wantedBlankLines + 1)) +
                                (link == null ? "" : link + newLine + newLine) +
                                (needsDivider ? "---" + newLine + newLine : "") +
                                (anchor == null ? "" : anchor + newLine);
                if (between == wanted) continue;

                string message = link != null ? "put the release link below the version heading"
                    : needsDivider ? "put --- between versions"
                    : anchor != null ? "put the version's anchor directly above its heading"
                    : blankLines != wantedBlankLines ? wantedBlankLines == 0 ? "remove the blank line above" : "leave one blank line above"
                    : "remove the spaces or mixed line endings above";
                yield return (line.Start, message, new StyleEdit(previous.End, between.Length, wanted));
            }

            if (lines.Count > 0 && text[lines[^1].End..] != newLine)
            {
                yield return (lines[^1].Start, "end the file with one line break", new StyleEdit(lines[^1].End, text.Length - lines[^1].End, newLine));
            }
        }

        private static bool HeadingDiffers(List<Line> lines, int heading)
        {
            // An anchor and a link that agree with each other point to a typo in the heading
            return heading > 0 &&
                   heading + 1 < lines.Count &&
                   VersionOf(lines[heading]) is { } version &&
                   SourceLine().Match(lines[heading + 1].Text).Groups["tag"] is { Success: true } tag &&
                   tag.Value != version &&
                   lines[heading - 1].Text == Anchor(tag.Value);
        }

        private static string MissingLink(List<Line> lines, int heading)
        {
            // The other versions show which repository published the releases
            if (VersionOf(lines[heading]) is not { } version ||
                (lines[heading + 1].Kind == Block.Text && lines[heading + 1].Text.Contains("](https://github.com/", StringComparison.Ordinal)))
            {
                return null;
            }

            Group address = lines
                .Index()
                .OrderBy(l => Math.Abs(l.Index - heading))
                .Select(l => SourceLine().Match(l.Item.Text))
                .FirstOrDefault(m => m.Groups["tag"].Success)?.Groups["address"];
            return address == null ? null : $"_[{address.Value["https://github.com/".Length..]}]({address.Value}/releases/tag/{version})_";
        }

        private static int BlankLines(Block previous, Block current, int actual)
        {
            if (previous == Block.Anchor || (previous is Block.Bullet or Block.Wrapped && current == Block.Bullet))
            {
                return 0;
            }

            return previous == current && current is Block.Text or Block.Quote ? Math.Clamp(actual, 0, 1) : 1;
        }

        private static IEnumerable<(int Position, string Rule, string Message)> Versions(List<Line> lines)
        {
            const string rule = "changelog-version";
            Match newer = null;
            var seriesDates = new Dictionary<string, string>();
            for (int i = 0; i < lines.Count; i++)
            {
                Line line = lines[i];
                if (line.Kind == Block.Divider && i + 1 < lines.Count && lines[i + 1].Kind is not (Block.Anchor or Block.Version))
                {
                    yield return (line.Start, rule, "use --- only between versions");
                }

                if (line.Kind != Block.Version) continue;

                Match heading = VersionHeading().Match(line.Text);
                if (!heading.Success ||
                    !DateTime.TryParseExact(heading.Groups["date"].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                {
                    yield return (line.Start, rule, "write the heading as ## [1.2.3] - YYYY-MM-DD");
                    continue;
                }

                if (newer != null && Number(heading) >= Number(newer))
                {
                    yield return (line.Start, rule, "list versions from newest to oldest, each once");
                }
                else if (seriesDates.TryGetValue(Series(heading), out string newerDate) && string.CompareOrdinal(heading.Groups["date"].Value, newerDate) > 0)
                {
                    yield return (line.Start, rule, "date a version no later than the next one of its series");
                }

                if (HeadingDiffers(lines, i))
                {
                    yield return (line.Start, rule, "match the heading to its anchor and link, or correct both of them");
                }

                newer = heading;
                seriesDates[Series(heading)] = heading.Groups["date"].Value;
                bool hasSource = i + 1 < lines.Count && (SourceLine().IsMatch(lines[i + 1].Text) || MissingLink(lines, i) != null);
                if (!hasSource)
                {
                    yield return (line.Start, rule, "put the release or pull request link in italics below the heading");
                }
            }
        }

        private static IEnumerable<(int Position, string Rule, string Message)> Entries(List<Line> lines)
        {
            const string rule = "changelog-entry";
            var sections = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int versions = 0;
            string section = null;
            for (int i = 0; i < lines.Count; i++)
            {
                Line line = lines[i];
                if (line.Kind == Block.Version)
                {
                    versions++;
                    section = null;
                    sections.Clear();
                }
                else if (versions > 0 && line.Kind == Block.Section)
                {
                    section = line.Text;
                    Match heading = SectionHeading().Match(section);
                    if (!heading.Success)
                    {
                        yield return (line.Start, rule, "write the section as ### type — subject, with feat, fix, refactor, build, test, or misc");
                    }
                    else if (!sections.Add(section))
                    {
                        yield return (line.Start, rule, "join the sections with the same name");
                    }
                    else if (i + 1 == lines.Count || lines[i + 1].Kind != Block.Bullet)
                    {
                        yield return (line.Start, rule, "start the section with an entry, or remove it");
                    }

                    if (versions == 1 && heading.Groups["type"].Value == "test" && section != "### test — regression coverage")
                    {
                        yield return (line.Start, rule, "name the section ### test — regression coverage");
                    }
                }
                else if (versions > 0 && line.Kind == Block.Wrapped)
                {
                    yield return (line.Start, rule, "write each entry on one line, without nested bullets");
                }
                else if (versions > 0 && line.Kind == Block.Bullet && (i + 1 == lines.Count || lines[i + 1].Kind != Block.Wrapped))
                {
                    if (SuiteCount().IsMatch(line.Text) && !lines[i - 1].Text.StartsWith("### test ", StringComparison.Ordinal))
                    {
                        yield return (line.Start, rule, "start the test section with the managed suite count");
                    }

                    foreach (string message in Entry(line.Text, section, versions == 1))
                        yield return (line.Start, rule, message);
                }
            }
        }

        private static IEnumerable<string> Entry(string text, string section, bool newest)
        {
            if (StrikeMark().Count(text) % 2 != 0)
            {
                yield return "close the ~~ mark";
            }

            string entry = StrikeMark().Replace(BulletMarker().Replace(text, ""), "");
            if (!SentenceEnd().IsMatch(entry))
            {
                yield return "end the entry with a period";
            }

            if (Attribution().IsMatch(entry))
            {
                if (section != null)
                {
                    yield return "put the attribution directly below the release link";
                }

                if (!AttributionForm().IsMatch(entry))
                {
                    yield return "write the attribution as Adapting [work](link) by [name](link) — relationship.";
                }

                yield break;
            }

            if (section == null)
            {
                yield return "put the entry in a section";
            }

            Match lead = Lead().Match(entry);
            if (!lead.Success)
            {
                yield return "start the entry with a bold lead-in and an em dash, without a period or colon";
            }
            else if (newest && Literal().Replace(entry[lead.Length..], "").Contains('—'))
            {
                yield return "use commas, parentheses, or a second sentence instead of another em dash";
            }
        }

        private static IEnumerable<(int Position, string Message, StyleEdit Edit)> TestCountEdits(List<Line> lines)
        {
            (Line Line, Group Before)? later = null;
            foreach (Line line in lines)
            {
                Match count = SuiteCount().Match(line.Text);
                if (!count.Success) continue;

                // Each count continues from the last one recorded in an earlier release
                string last = count.Groups["after"].Value;
                if (later is { } entry && entry.Before.Value != last)
                {
                    yield return (entry.Line.Start, $"start the test count at {last}, the last recorded one", new StyleEdit(
                        entry.Line.Start + entry.Before.Index,
                        entry.Before.Length,
                        last));
                }

                later = (line, count.Groups["before"]);
            }
        }

        private static IEnumerable<(int Position, string Rule, string Message)> Links(List<Line> lines)
        {
            const string rule = "changelog-link";
            HashSet<string> known = [.. lines.Select(VersionOf).Where(v => v != null)];
            string version = null;
            var newer = new HashSet<string>();
            foreach (Line line in lines.Where(l => l.Kind != Block.Code))
            {
                if (VersionOf(line) is { } next)
                {
                    newer.Add(next);
                    version = next;
                }

                foreach (Match note in ForwardNote().Matches(line.Text))
                {
                    if (VersionLink().Matches(note.Value) is { Count: > 0 } targets && !targets.Any(t => newer.Contains(t.Groups["target"].Value)))
                    {
                        yield return (line.Start, rule, "link an italic note to the later version that changed this");
                    }
                }

                foreach (Match link in VersionLink().Matches(line.Text))
                {
                    string target = link.Groups["target"].Value;
                    if (!known.Contains(target))
                    {
                        yield return (line.Start, rule, $"#{target} is not a version in this file");
                    }
                    else if (link.Groups["label"].Value != target)
                    {
                        yield return (line.Start, rule, $"label the link {target}, like its target");
                    }
                    else if (target == version)
                    {
                        yield return (line.Start, rule, "link to another version, not to this one");
                    }
                }
            }
        }

        private static string VersionOf(Line line) => line.Kind == Block.Version && VersionHeading().Match(line.Text) is { Success: true } heading ? heading.Groups["version"].Value : null;

        private static string Series(Match heading) => Number(heading).ToString(2);

        private static Version Number(Match heading) => Version.Parse(heading.Groups["version"].Value.TrimStart('v'));

        private static string Anchor(string version) => $"<a id=\"{version}\"></a>";

        [GeneratedRegex(@"^ {0,3}([-*_])(?:[ \t]*\1){2,}$")]
        private static partial Regex DividerLine();

        [GeneratedRegex(@"^\s*(?<mark>[-*+])\s+")]
        private static partial Regex BulletMarker();

        [GeneratedRegex(@"^## \[(?<version>v?\d+\.\d+\.\d+)\] - (?<date>\d{4}-\d{2}-\d{2})(?: \(Alpha\))?$")]
        private static partial Regex VersionHeading();

        [GeneratedRegex(@"^_\[[^\]]+\]\((?<address>https://github\.com/[^)\s]+?)(?:/releases/tag/(?<tag>[^)\s/]+))?\)(?: by \[[^\]]+\]\([^)\s]+\))?_$")]
        private static partial Regex SourceLine();

        [GeneratedRegex(@"^### (?<type>feat|fix|refactor|build|test|misc) — \S")]
        private static partial Regex SectionHeading();

        [GeneratedRegex("^(?:Adapting|Incorporating) ")]
        private static partial Regex Attribution();

        [GeneratedRegex(@"\[[^\]]+\]\([^)\s]+\) by \[[^\]]+\]\([^)\s]+\) — \S")]
        private static partial Regex AttributionForm();

        [GeneratedRegex(@"(?<![*\w])\*(?=[A-Z])[^*]+(?<!\s)\*(?!\*)")]
        private static partial Regex ForwardNote();

        [GeneratedRegex(@"^(?: {2}|\t)")]
        private static partial Regex Indented();

        [GeneratedRegex("^<a id=\"[^\"]*\"></a>$")]
        private static partial Regex AnchorLine();

        [GeneratedRegex(@"^\*\*.+?(?<![.:])\*\* — (?=\S)")]
        private static partial Regex Lead();

        [GeneratedRegex(@"[.!?][)*""”]*$")]
        private static partial Regex SentenceEnd();

        [GeneratedRegex(@"`[^`]*`|""[^""]*""|“[^”]*”")]
        private static partial Regex Literal();

        [GeneratedRegex("~~")]
        private static partial Regex StrikeMark();

        [GeneratedRegex(@"^- \*\*Managed suite — (?<before>[\d,]+) → (?<after>[\d,]+) tests\*\*")]
        private static partial Regex SuiteCount();

        [GeneratedRegex(@"\[(?<label>[^\]]*)\]\(#(?<target>[^)]*)\)")]
        private static partial Regex VersionLink();
    }
}
