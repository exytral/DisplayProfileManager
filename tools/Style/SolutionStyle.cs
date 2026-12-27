using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace DisplayProfileManager.SourceStyle
{
    internal static partial class SolutionStyle
    {
        private const string SolutionFile = "DisplayProfileManager.sln";
        private const string FolderType = "2150E333-8FDC-42A3-9474-1A3956D46DE8";

        public static IEnumerable<StyleFinding> Check(string root)
        {
            Solution solution = Load(root, out string error);
            if (error != null)
            {
                return [new StyleFinding(SolutionFile, 1, "sln-items", error)];
            }

            if (solution == null)
            {
                return [];
            }

            var findings = new List<StyleFinding>();
            foreach (string project in solution.MissingProjects)
                findings.Add(new StyleFinding(SolutionFile, 1, "sln-projects", $"add {project} to the solution"));

            foreach (string file in solution.MissingItems)
                findings.Add(new StyleFinding(SolutionFile, 1, "sln-items", $"add {file} to the solution folder for its directory"));

            foreach ((int line, string file) in solution.StaleItems)
                findings.Add(new StyleFinding(SolutionFile, line + 1, "sln-items", $"remove {file}; the file no longer exists"));

            findings.AddRange(LayoutFindings(solution));
            return findings;
        }

        internal static IEnumerable<StyleFinding> LayoutFindings(string text) => LayoutFindings(new Solution(text));

        private static IEnumerable<StyleFinding> LayoutFindings(Solution solution)
        {
            int[] unsorted = [.. solution.UnsortedSections()];
            foreach (int line in unsorted)
            {
                yield return new StyleFinding(SolutionFile, line + 1, "sln-items", "keep the folder's items in name order");
            }

            if (unsorted.Length == 0 && solution.NeedsTidy())
            {
                yield return new StyleFinding(SolutionFile, 1, "sln-items", "remove empty item sections and folders with no items or children");
            }
        }

        public static int Fix(string root)
        {
            Solution solution = Load(root, out _);
            if (solution == null || solution.MissingItems.Count == 0 && solution.StaleItems.Count == 0 && !solution.NeedsTidy())
            {
                return 0;
            }

            foreach ((int line, _) in solution.StaleItems.OrderByDescending(s => s.Line))
                solution.Lines.RemoveAt(line);

            solution.Parse();
            foreach (string file in solution.MissingItems)
                solution.AddItem(file);

            solution.Tidy();
            string path = Path.Combine(root, SolutionFile);
            File.WriteAllText(path, string.Join(solution.Newline, solution.Lines), new UTF8Encoding(true));
            return 1;
        }

        internal static bool NeedsTidy(string text) => new Solution(text).NeedsTidy();

        internal static string RemoveItem(string text, string file)
        {
            var solution = new Solution(text);
            solution.Lines.RemoveAt(solution.Items[file].Line);
            solution.Parse();
            solution.Tidy();
            return string.Join(solution.Newline, solution.Lines);
        }

        internal static string AddItem(string text, string file)
        {
            var solution = new Solution(text);
            solution.AddItem(file);
            solution.Tidy();
            return string.Join(solution.Newline, solution.Lines);
        }

        private static Solution Load(string root, out string error)
        {
            error = null;
            string path = Path.Combine(root, SolutionFile);
            if (!File.Exists(path) || !Directory.Exists(Path.Combine(root, ".git")) && !File.Exists(Path.Combine(root, ".git")))
            {
                return null;
            }

            List<string> tracked = TrackedFiles(root, out error);
            if (tracked == null)
            {
                return null;
            }

            string text = File.ReadAllText(path);
            var solution = new Solution(text);
            List<string> visible = [.. tracked.Where(f => !StyleRunner.IsSkipped(root, f) && File.Exists(Path.Combine(root, f)))];
            string[] projects = [.. visible.Where(f => f.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) ||
                                                       f.EndsWith(".vcxproj", StringComparison.OrdinalIgnoreCase))];
            string[] projectFolders = [.. projects.Select(p => Path.GetDirectoryName(p).Replace('\\', '/') + "/")];
            solution.MissingProjects = [.. projects.Where(p => !solution.Projects.Contains(p))];
            solution.MissingItems = [.. visible.Where(f => f != SolutionFile &&
                                                           !projectFolders.Any(d => f.StartsWith(d, StringComparison.OrdinalIgnoreCase)) &&
                                                           !solution.Items.ContainsKey(f))];
            solution.StaleItems = [.. solution.Items
                .Where(i => !File.Exists(Path.Combine(root, i.Key)))
                .Select(i => (i.Value.Line, i.Key))
                .OrderBy(s => s.Line)];
            return solution;
        }

        private static List<string> TrackedFiles(string root, out string error)
        {
            // Untracked files are local, so the solution is compared with what git tracks
            error = null;
            try
            {
                var start = new ProcessStartInfo("git", "ls-files -z")
                {
                    WorkingDirectory = root,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    StandardOutputEncoding = Encoding.UTF8
                };
                using Process git = Process.Start(start);
                var stderr = git.StandardError.ReadToEndAsync();
                string output = git.StandardOutput.ReadToEnd();
                git.WaitForExit();
                if (git.ExitCode == 0)
                {
                    return [.. output.Split('\0', StringSplitOptions.RemoveEmptyEntries)];
                }

                error = "git ls-files failed, so solution items were not checked: " + stderr.Result.Trim();
                return null;
            }
            catch (System.ComponentModel.Win32Exception e)
            {
                error = "git could not run, so solution items were not checked: " + e.Message;
                return null;
            }
        }

        private sealed partial class Solution
        {
            public Solution(string text)
            {
                Newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
                Lines = [.. text.Split(Newline)];
                Parse();
            }

            public string Newline { get; }

            public List<string> Lines { get; }

            public HashSet<string> Projects { get; } = new(StringComparer.OrdinalIgnoreCase);

            public Dictionary<string, (int Line, string Folder)> Items { get; } = new(StringComparer.OrdinalIgnoreCase);

            public List<string> MissingProjects { get; set; } = [];

            public List<string> MissingItems { get; set; } = [];

            public List<(int Line, string File)> StaleItems { get; set; } = [];

            private Dictionary<string, string> Folders { get; } = new(StringComparer.OrdinalIgnoreCase);

            private Dictionary<string, string> Parents { get; } = new(StringComparer.OrdinalIgnoreCase);

            public void Parse()
            {
                Projects.Clear();
                Items.Clear();
                Folders.Clear();
                Parents.Clear();
                string current = null;
                bool items = false;
                bool nested = false;
                for (int i = 0; i < Lines.Count; i++)
                {
                    Match project = ProjectLine().Match(Lines[i]);
                    Match item = ItemLine().Match(Lines[i]);
                    Match parent = NestedLine().Match(Lines[i]);
                    if (project.Success)
                    {
                        current = project.Groups["guid"].Value;
                        if (project.Groups["type"].Value == FolderType)
                            Folders[current] = project.Groups["name"].Value;
                        else
                            Projects.Add(project.Groups["path"].Value.Replace('\\', '/'));
                    }
                    else if (Lines[i].Contains("ProjectSection(SolutionItems)", StringComparison.Ordinal))
                    {
                        items = true;
                    }
                    else if (Lines[i].Trim() == "EndProjectSection")
                    {
                        items = false;
                    }
                    else if (items && item.Success && current != null)
                    {
                        Items[item.Groups["path"].Value.Replace('\\', '/')] = (i, current);
                    }
                    else if (Lines[i].Contains("GlobalSection(NestedProjects)", StringComparison.Ordinal))
                    {
                        nested = true;
                    }
                    else if (nested && Lines[i].Trim() == "EndGlobalSection")
                    {
                        nested = false;
                    }
                    else if (nested && parent.Success)
                    {
                        Parents[parent.Groups["child"].Value] = parent.Groups["parent"].Value;
                    }
                }
            }

            public IEnumerable<int> UnsortedSections()
            {
                foreach ((int start, int end) in Sections())
                {
                    List<string> entries = Lines.GetRange(start + 1, end - start - 1);
                    if (!entries.SequenceEqual(entries.Order(StringComparer.OrdinalIgnoreCase)))
                    {
                        yield return start;
                    }
                }
            }

            public bool NeedsTidy()
            {
                var copy = new Solution(string.Join(Newline, Lines));
                copy.Tidy();
                return !copy.Lines.SequenceEqual(Lines);
            }

            public void Tidy()
            {
                foreach ((int start, int end) in Sections().Reverse())
                {
                    if (end == start + 1)
                    {
                        Lines.RemoveRange(start, 2);
                    }
                    else
                    {
                        List<string> entries = [.. Lines.GetRange(start + 1, end - start - 1).Order(StringComparer.OrdinalIgnoreCase)];
                        Lines.RemoveRange(start + 1, entries.Count);
                        Lines.InsertRange(start + 1, entries);
                    }
                }

                Parse();
                bool removed = true;
                while (removed)
                {
                    removed = false;
                    foreach (string folder in Folders.Keys)
                    {
                        if (Items.Values.Any(i => i.Folder == folder) || Parents.ContainsValue(folder)) continue;

                        int header = Lines.FindIndex(l => ProjectLine().Match(l) is { Success: true } m && m.Groups["guid"].Value == folder);
                        int end = Lines.FindIndex(header, l => l == "EndProject");
                        Lines.RemoveRange(header, end - header + 1);
                        Lines.RemoveAll(l => NestedLine().Match(l) is { Success: true } m && m.Groups["child"].Value == folder);
                        Parse();
                        removed = true;
                        break;
                    }
                }
            }

            private IEnumerable<(int Start, int End)> Sections()
            {
                List<(int, int)> sections = [];
                for (int i = 0; i < Lines.Count; i++)
                {
                    if (!Lines[i].Contains("ProjectSection(SolutionItems)", StringComparison.Ordinal)) continue;

                    int end = Lines.FindIndex(i, l => l.Trim() == "EndProjectSection");
                    sections.Add((i, end));
                    i = end;
                }

                return sections;
            }

            public void AddItem(string file)
            {
                string directory = file.Contains('/') ? file[..file.LastIndexOf('/')] : string.Empty;
                string folder = FolderFor(directory);
                string entry = "\t\t" + file.Replace('/', '\\') + " = " + file.Replace('/', '\\');
                int header = Lines.FindIndex(l => ProjectLine().Match(l) is { Success: true } m && m.Groups["guid"].Value == folder);
                int end = Lines.FindIndex(header, l => l == "EndProject");
                int section = Lines.FindIndex(header, end - header, l => l.Contains("ProjectSection(SolutionItems)", StringComparison.Ordinal));
                if (section < 0)
                {
                    Lines.InsertRange(header + 1, ["\tProjectSection(SolutionItems) = preProject", entry, "\tEndProjectSection"]);
                }
                else
                {
                    Lines.Insert(section + 1, entry);
                }

                Parse();
            }

            private string FolderFor(string directory)
            {
                if (directory.Length == 0)
                {
                    return Items.Where(i => !i.Key.Contains('/')).Select(i => i.Value.Folder).FirstOrDefault() ?? AddFolder("Solution Items", null, directory);
                }

                string parentDirectory = directory.Contains('/') ? directory[..directory.LastIndexOf('/')] : string.Empty;
                string parent = FolderFor(parentDirectory);
                string name = directory[(directory.LastIndexOf('/') + 1)..];
                string byName = Folders
                    .Where(f => f.Value.Equals(name, StringComparison.OrdinalIgnoreCase) && Parents.GetValueOrDefault(f.Key) == parent)
                    .Select(f => f.Key)
                    .FirstOrDefault();
                string byItems = Items
                    .Where(i => i.Key.StartsWith(directory + "/", StringComparison.OrdinalIgnoreCase) && !i.Key[(directory.Length + 1)..].Contains('/'))
                    .Select(i => i.Value.Folder)
                    .FirstOrDefault();
                return byName ?? byItems ?? AddFolder(name, parent, directory);
            }

            private string AddFolder(string name, string parent, string directory)
            {
                // The id comes from the directory, so the same fix on another checkout writes the same solution
                string guid = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes("sln-folder:" + directory)).AsSpan(0, 16)).ToString("D").ToUpperInvariant();
                int global = Lines.IndexOf("Global");
                Lines.InsertRange(global, [$"Project(\"{{{FolderType}}}\") = \"{name}\", \"{name}\", \"{{{guid}}}\"", "EndProject"]);
                if (parent != null)
                {
                    int nested = Lines.FindIndex(l => l.Contains("GlobalSection(NestedProjects)", StringComparison.Ordinal));
                    if (nested < 0)
                    {
                        nested = Lines.IndexOf("EndGlobal");
                        Lines.InsertRange(nested, ["\tGlobalSection(NestedProjects) = preSolution", "\tEndGlobalSection"]);
                    }

                    int end = Lines.FindIndex(nested, l => l.Trim() == "EndGlobalSection");
                    Lines.Insert(end, $"\t\t{{{guid}}} = {{{parent}}}");
                }

                Parse();
                return guid;
            }

            [GeneratedRegex(@"^Project\(""\{(?<type>[^}]+)\}""\) = ""(?<name>[^""]+)"", ""(?<path>[^""]+)"", ""\{(?<guid>[^}]+)\}""")]
            private static partial Regex ProjectLine();

            [GeneratedRegex(@"^\t\t(?<path>[^=]+?) = \k<path>$")]
            private static partial Regex ItemLine();

            [GeneratedRegex(@"^\t\t\{(?<child>[^}]+)\} = \{(?<parent>[^}]+)\}$")]
            private static partial Regex NestedLine();
        }
    }
}
