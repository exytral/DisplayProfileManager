using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DisplayProfileManager.SourceStyle
{
    internal static class StyleCommands
    {
        private const string Usage = "Usage: dotnet run --project tools/Style -- check|fix|report|spelling|audit|probe <word>";

        public static int Run(string[] args, string directory, TextWriter error = null)
        {
            error ??= Console.Error;
            string command = args.FirstOrDefault() ?? "check";
            string root = StyleRunner.FindRepoRoot(directory);
            if (root == null)
            {
                error.WriteLine("Run this inside the repository");
                return 2;
            }

            switch (command)
            {
                case "check":
                    return Print(StyleRunner.Check(root));
                case "fix":
                    int changed = StyleRunner.Fix(root);
                    Console.WriteLine($"Fixed {changed} file(s)");
                    return Print(StyleRunner.Check(root));
                case "report":
                    Print(StyleRunner.Report(root));
                    return 0;
                case "audit":
                    foreach (string entry in BritishSpellingFinder.Audit())
                        Console.WriteLine(entry);

                    return 0;
                case "probe" when args.Length < 2:
                    error.WriteLine(Usage);
                    return 2;
                case "probe":
                    Console.WriteLine(BritishSpellingFinder.Probe(args[1]));
                    return 0;
                case "spelling":
                    Print(BritishSpellingFinder.Find(root));
                    return 0;
                default:
                    error.WriteLine(Usage);
                    return 2;
            }
        }

        private static int Print(IReadOnlyList<StyleFinding> findings)
        {
            foreach (StyleFinding finding in findings)
                Console.WriteLine(finding);

            Console.WriteLine(findings.Count == 0 ? "No style findings" : $"{findings.Count} style finding(s), see styles/SOURCE.md");
            return findings.Count == 0 ? 0 : 1;
        }
    }
}
