using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DisplayProfileManager.SourceStyle
{
    internal sealed record StyleFinding(string File, int Line, string Rule, string Message)
    {
        public override string ToString() => $"{File}:{Line}: {Rule}: {Message}";
    }

    internal readonly record struct StyleEdit(int Start, int Length, string Text);

    internal static class StyleRunner
    {
        private static readonly string[] _cSharpFolders = ["DisplayProfileManager", "DisplayProfileManager.Tests", "tools/Style"];

        private static readonly string[] _nativeFolders =
        [
            "DisplayProfileManager.AmdVrr",
            "DisplayProfileManager.SetupBootstrap",
            "DisplayProfileManager.SetupBootstrap.Tests",
            "DisplayProfileManager.ShellExt",
            "DisplayProfileManager.ShellExt.Tests"
        ];

        private static readonly string[] _xamlFolders = ["DisplayProfileManager"];
        private static readonly ConcurrentDictionary<string, string[]> _excludedPaths = new(StringComparer.OrdinalIgnoreCase);

        private static readonly string[] _skippedFolders =
        [
            "/bin/",
            "/obj/",
            "/.git/",
            "/.vs/",
            "/.vscode/",
            "/node_modules/",
            "/packages/",
            "/sdk/",
            "/.sdk/"
        ];

        public const string RuleSamples = "DisplayProfileManager.Tests/SourceLayout/SourceLayoutTests.cs";

        public static string FindRepoRoot(string start)
        {
            var dir = new DirectoryInfo(start);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "DisplayProfileManager.sln")))
                dir = dir.Parent;

            return dir?.FullName;
        }

        public static IReadOnlyList<StyleFinding> Check(string root)
        {
            var findings = new List<StyleFinding>();
            foreach ((string relative, string text) in CSharpFiles(root))
                findings.AddRange(CSharpStyle.Check(relative, text));

            foreach ((string relative, string text) in NativeFiles(root))
                findings.AddRange(NativeStyle.Check(relative, text));

            foreach ((string relative, string text) in XamlFiles(root))
                findings.AddRange(XamlStyle.Check(relative, text));

            foreach ((string relative, string text) in TextFiles(root))
            {
                findings.AddRange(Spelling.Check(relative, text));
                findings.AddRange(SerialComma.Check(relative, text));
                findings.AddRange(AppName.Check(relative, text));
                if (MarkdownStyle.Covers(relative))
                    findings.AddRange(MarkdownStyle.Check(relative, text));

                if (ChangelogStyle.Covers(relative))
                    findings.AddRange(ChangelogStyle.Check(relative, text));
            }

            findings.AddRange(SolutionStyle.Check(root));
            return findings;
        }

        public static IReadOnlyList<StyleFinding> Report(string root)
        {
            var findings = new List<StyleFinding>(Check(root));
            foreach ((string relative, string text) in CSharpFiles(root))
                findings.AddRange(CSharpStyle.Advise(relative, text));

            return findings;
        }

        public static int Fix(string root)
        {
            int changed = 0;
            foreach ((string relative, string text) in CSharpFiles(root))
                changed += Write(root, relative, text, Spelling.Fix(relative, CSharpStyle.Fix(relative, text)));

            foreach ((string relative, string text) in XamlFiles(root))
                changed += Write(root, relative, text, Spelling.Fix(relative, XamlStyle.Fix(text)));

            foreach ((string relative, string text) in TextFiles(root).Where(f => !f.Relative.EndsWith(".cs", StringComparison.Ordinal) &&
                                                                                  !f.Relative.EndsWith(".xaml", StringComparison.Ordinal)))
            {
                string after = Spelling.Fix(relative, text);
                if (MarkdownStyle.Covers(relative))
                    after = MarkdownStyle.Fix(after);

                if (ChangelogStyle.Covers(relative))
                    after = ChangelogStyle.Fix(after);

                changed += Write(root, relative, text, after);
            }

            return changed + SolutionStyle.Fix(root);
        }

        public static string Apply(string text, IEnumerable<StyleEdit> edits)
        {
            var accepted = new List<StyleEdit>();
            foreach (StyleEdit edit in edits.OrderBy(e => e.Start).ThenByDescending(e => e.Length))
            {
                if (accepted.Count > 0 && edit.Start < accepted[^1].Start + Math.Max(accepted[^1].Length, 1)) continue;

                accepted.Add(edit);
            }

            for (int i = accepted.Count - 1; i >= 0; i--)
                text = text.Remove(accepted[i].Start, accepted[i].Length).Insert(accepted[i].Start, accepted[i].Text);

            return text;
        }

        public static int LineOf(string text, int position)
        {
            int line = 1;
            for (int i = 0; i < position && i < text.Length; i++)
            {
                if (text[i] == '\n')
                    line++;
            }

            return line;
        }

        private static int Write(string root, string relative, string before, string after)
        {
            if (after == before)
            {
                return 0;
            }

            string path = Path.Combine(root, relative);
            byte[] original = File.ReadAllBytes(path);
            bool bom = original.Length >= 3 && original[0] == 0xEF && original[1] == 0xBB && original[2] == 0xBF;
            File.WriteAllText(path, after, new System.Text.UTF8Encoding(bom));
            return 1;
        }

        private static IEnumerable<(string Relative, string Text)> CSharpFiles(string root) => Files(root, _cSharpFolders, "*.cs").Where(f => !f.Relative.EndsWith(".g.cs", StringComparison.Ordinal));

        private static IEnumerable<(string Relative, string Text)> NativeFiles(string root)
        {
            return Files(
                root,
                _nativeFolders,
                "*.*").Where(f => f.Relative.EndsWith(".cpp", StringComparison.Ordinal) || f.Relative.EndsWith(".h", StringComparison.Ordinal));
        }

        private static IEnumerable<(string Relative, string Text)> XamlFiles(string root) => Files(root, _xamlFolders, "*.xaml");

        private static IEnumerable<(string Relative, string Text)> TextFiles(string root)
        {
            foreach ((string relative, string text) in Files(root, ["."], "*.*"))
            {
                if (Spelling.Covers(relative))
                {
                    yield return (relative, text);
                }
            }
        }

        public static bool IsSkipped(string root, string relative)
        {
            string[] excluded = _excludedPaths.GetOrAdd(root, r =>
            {
                string excludeFile = Path.Combine(r, ".style-exclude");
                return File.Exists(excludeFile) ? [.. File.ReadAllLines(excludeFile).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#'))] : [];
            });
            return _skippedFolders.Any(s => ("/" + relative).Contains(s, StringComparison.OrdinalIgnoreCase)) ||
                   excluded.Any(e => relative.StartsWith(e, StringComparison.OrdinalIgnoreCase));
        }

        private static IEnumerable<(string Relative, string Text)> Files(string root, string[] folders, string pattern)
        {
            foreach (string folder in folders)
            {
                string start = Path.Combine(root, folder);
                if (!Directory.Exists(start)) continue;

                foreach (string path in Directory.EnumerateFiles(start, pattern, SearchOption.AllDirectories).Order(StringComparer.Ordinal))
                {
                    string relative = Path.GetRelativePath(root, path).Replace('\\', '/');
                    if (IsSkipped(root, relative)) continue;

                    yield return (relative, File.ReadAllText(path));
                }
            }
        }
    }
}
