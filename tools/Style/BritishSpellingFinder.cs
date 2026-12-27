using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace DisplayProfileManager.SourceStyle
{
    internal static partial class BritishSpellingFinder
    {
        private static readonly (string British, string American)[] _endings =
        [
            ("isation", "ization"),
            ("isations", "izations"),
            ("ise", "ize"),
            ("ises", "izes"),
            ("ised", "ized"),
            ("ising", "izing"),
            ("iser", "izer"),
            ("isers", "izers"),
            ("yse", "yze"),
            ("ysed", "yzed"),
            ("ysing", "yzing"),
            ("our", "or"),
            ("ours", "ors"),
            ("oured", "ored"),
            ("ouring", "oring"),
            ("ourite", "orite"),
            ("ourable", "orable"),
            ("tre", "ter"),
            ("tres", "ters"),
            ("ogue", "og"),
            ("ogues", "ogs"),
            ("ence", "ense"),
            ("ences", "enses"),
            ("mme", "m"),
            ("mmes", "ms"),
            ("lled", "led"),
            ("lling", "ling"),
            ("ller", "ler"),
            ("llers", "lers"),
        ];

        private static readonly string[] _doubledL =
        [
            "cancel",
            "label",
            "model",
            "signal",
            "level",
            "total",
            "fuel",
            "marshal",
            "channel",
            "dial",
            "tunnel",
            "counsel",
            "travel",
            "equal",
            "panel",
            "quarrel",
            "jewel",
            "pedal",
            "rival",
            "shovel",
            "funnel",
            "parcel",
            "barrel",
            "grovel",
            "marvel",
            "snorkel",
            "swivel",
            "yodel",
            "duel"
        ];

        public static IReadOnlyList<StyleFinding> Find(string root)
        {
            var factory = (ISpellCheckerFactory)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("7AB36653-1796-484B-BDFA-E74F1DB7C1DC")));
            if (factory.IsSupported("en-US") == 0)
            {
                return [new StyleFinding(".", 0, "spelling", "Windows needs the en-US spelling dictionary for this report")];
            }

            ISpellChecker american = factory.CreateSpellChecker("en-US");
            var first = new Dictionary<string, StyleFinding>(StringComparer.Ordinal);
            var checkedWords = new HashSet<string>(StringComparer.Ordinal);
            foreach (string path in Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                string relative = Path.GetRelativePath(root, path).Replace('\\', '/');
                if (!Spelling.Covers(relative) || StyleRunner.IsSkipped(root, relative))
                {
                    continue;
                }

                string text = File.ReadAllText(path);
                foreach (Match match in Word().Matches(text))
                {
                    foreach (string part in Spelling.SplitWords(match.Value))
                    {
                        string word = part.ToLowerInvariant();
                        if (word.Length < 5 || Spelling.IsKnown(word) || !checkedWords.Add(word))
                        {
                            continue;
                        }

                        string candidate = AmericanForm(word);
                        if (candidate != null && candidate != word && HasError(american, word) && !HasError(american, candidate))
                        {
                            first[word] = new StyleFinding(relative, StyleRunner.LineOf(text, match.Index), "spelling", $"{word} -> {candidate}");
                        }
                    }
                }
            }

            return [.. first.Values];
        }

        private static string AmericanForm(string word)
        {
            foreach ((string british, string american) in _endings.OrderByDescending(e => e.British.Length))
            {
                if (!word.EndsWith(british, StringComparison.Ordinal) || word.Length < british.Length + 3)
                {
                    continue;
                }

                string stem = word[..^british.Length];
                if (british.StartsWith("ll", StringComparison.Ordinal) && !_doubledL.Any(d => (stem + "l").EndsWith(d, StringComparison.Ordinal)))
                {
                    return null;
                }

                return stem + american;
            }

            return word switch
            {
                "grey" => "gray",
                "whilst" => "while",
                "amongst" => "among",
                "learnt" => "learned",
                "spelt" => "spelled",
                "judgement" => "judgment",
                "acknowledgement" => "acknowledgment",
                "fulfil" => "fulfill",
                "enrol" => "enroll",
                "artefact" => "artifact",
                "ageing" => "aging",
                "practise" => "practice",
                "queueing" => "queuing",
                "aluminium" => "aluminum",
                "sceptical" => "skeptical",
                _ => null,
            };
        }

        public static IEnumerable<string> Audit()
        {
            ISpellChecker american = ((ISpellCheckerFactory)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("7AB36653-1796-484B-BDFA-E74F1DB7C1DC")))).CreateSpellChecker("en-US");
            return Spelling.Entries.Where(e => HasError(american, e.Value)).Select(e => $"{e.Key} -> {e.Value}");
        }

        public static string Probe(string word)
        {
            var factory = (ISpellCheckerFactory)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("7AB36653-1796-484B-BDFA-E74F1DB7C1DC")));
            return $"us={factory.IsSupported("en-US")} usError={HasError(factory.CreateSpellChecker("en-US"), word)} american={AmericanForm(word)}";
        }

        private static bool HasError(ISpellChecker checker, string word)
        {
            IEnumSpellingError errors = checker.Check(word);
            return errors.Next(out _) == 0;
        }

        [GeneratedRegex(@"[A-Za-z]+")]
        private static partial Regex Word();

        [ComImport]
        [Guid("8E018A9D-2415-4677-BF08-794EA61F94BB")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISpellCheckerFactory
        {
            object SupportedLanguages { get; }

            int IsSupported([MarshalAs(UnmanagedType.LPWStr)] string languageTag);

            ISpellChecker CreateSpellChecker([MarshalAs(UnmanagedType.LPWStr)] string languageTag);
        }

        [ComImport]
        [Guid("B6FD0B71-E2BC-4653-8D05-F197E412770B")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISpellChecker
        {
            string LanguageTag { [return: MarshalAs(UnmanagedType.LPWStr)] get; }

            IEnumSpellingError Check([MarshalAs(UnmanagedType.LPWStr)] string text);
        }

        [ComImport]
        [Guid("803E3BD4-2828-4410-8290-418D1D73C762")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IEnumSpellingError
        {
            [PreserveSig]
            int Next([MarshalAs(UnmanagedType.IUnknown)] out object value);
        }
    }
}
