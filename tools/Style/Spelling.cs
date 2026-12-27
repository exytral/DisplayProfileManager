using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace DisplayProfileManager.SourceStyle
{
    internal static partial class Spelling
    {
        private static readonly string[] _extensions =
        [
            ".cs",
            ".xaml",
            ".md",
            ".ps1",
            ".py",
            ".pyw",
            ".iss",
            ".txt",
            ".h",
            ".cpp",
            ".config",
            ".csproj",
            ".props",
            ".yml"
        ];

        private static readonly string[] _skippedFiles =
        [
            "THIRD-PARTY-LICENSES.md",
            "LICENSE",
            "LICENSE.txt",
            "tools/Style/Spelling.cs",
            "tools/Style/BritishSpellingFinder.cs",
            StyleRunner.RuleSamples
        ];

        private static readonly Dictionary<string, string> _american = new(StringComparer.Ordinal)
        {
            ["acknowledgement"] = "acknowledgment",
            ["ageing"] = "aging",
            ["aluminium"] = "aluminum",
            ["amongst"] = "among",
            ["analyse"] = "analyze",
            ["analysed"] = "analyzed",
            ["analysing"] = "analyzing",
            ["apologise"] = "apologize",
            ["apologised"] = "apologized",
            ["apologiser"] = "apologizer",
            ["apologisers"] = "apologizers",
            ["apologises"] = "apologizes",
            ["apologising"] = "apologizing",
            ["artefact"] = "artifact",
            ["artefacts"] = "artifacts",
            ["authorisation"] = "authorization",
            ["authorisations"] = "authorizations",
            ["authorise"] = "authorize",
            ["authorised"] = "authorized",
            ["authoriser"] = "authorizer",
            ["authorisers"] = "authorizers",
            ["authorises"] = "authorizes",
            ["authorising"] = "authorizing",
            ["behaviour"] = "behavior",
            ["behavioural"] = "behavioral",
            ["behaviours"] = "behaviors",
            ["cancelled"] = "canceled",
            ["canceller"] = "canceler",
            ["cancellers"] = "cancelers",
            ["cancelling"] = "canceling",
            ["capitalisation"] = "capitalization",
            ["capitalisations"] = "capitalizations",
            ["capitalise"] = "capitalize",
            ["capitalised"] = "capitalized",
            ["capitaliser"] = "capitalizer",
            ["capitalisers"] = "capitalizers",
            ["capitalises"] = "capitalizes",
            ["capitalising"] = "capitalizing",
            ["categorisation"] = "categorization",
            ["categorisations"] = "categorizations",
            ["categorise"] = "categorize",
            ["categorised"] = "categorized",
            ["categoriser"] = "categorizer",
            ["categorisers"] = "categorizers",
            ["categorises"] = "categorizes",
            ["categorising"] = "categorizing",
            ["centralisation"] = "centralization",
            ["centralisations"] = "centralizations",
            ["centralise"] = "centralize",
            ["centralised"] = "centralized",
            ["centraliser"] = "centralizer",
            ["centralisers"] = "centralizers",
            ["centralises"] = "centralizes",
            ["centralising"] = "centralizing",
            ["centre"] = "center",
            ["centred"] = "centered",
            ["centres"] = "centers",
            ["channelled"] = "channeled",
            ["channeller"] = "channeler",
            ["channellers"] = "channelers",
            ["channelling"] = "channeling",
            ["characterisation"] = "characterization",
            ["characterisations"] = "characterizations",
            ["characterise"] = "characterize",
            ["characterised"] = "characterized",
            ["characteriser"] = "characterizer",
            ["characterisers"] = "characterizers",
            ["characterises"] = "characterizes",
            ["characterising"] = "characterizing",
            ["colour"] = "color",
            ["colourable"] = "colorable",
            ["coloured"] = "colored",
            ["colourful"] = "colorful",
            ["colouring"] = "coloring",
            ["colourless"] = "colorless",
            ["colours"] = "colors",
            ["counselled"] = "counseled",
            ["counselling"] = "counseling",
            ["customisation"] = "customization",
            ["customisations"] = "customizations",
            ["customise"] = "customize",
            ["customised"] = "customized",
            ["customiser"] = "customizer",
            ["customisers"] = "customizers",
            ["customises"] = "customizes",
            ["customising"] = "customizing",
            ["defence"] = "defense",
            ["deserialisation"] = "deserialization",
            ["deserialisations"] = "deserializations",
            ["deserialise"] = "deserialize",
            ["deserialised"] = "deserialized",
            ["deserialiser"] = "deserializer",
            ["deserialisers"] = "deserializers",
            ["deserialises"] = "deserializes",
            ["deserialising"] = "deserializing",
            ["dialled"] = "dialed",
            ["diallers"] = "dialers",
            ["dialling"] = "dialing",
            ["emphasise"] = "emphasize",
            ["emphasised"] = "emphasized",
            ["emphasiser"] = "emphasizer",
            ["emphasisers"] = "emphasizers",
            ["emphasises"] = "emphasizes",
            ["emphasising"] = "emphasizing",
            ["endeavour"] = "endeavor",
            ["endeavoured"] = "endeavored",
            ["endeavouring"] = "endeavoring",
            ["endeavours"] = "endeavors",
            ["enrol"] = "enroll",
            ["equalled"] = "equaled",
            ["equalling"] = "equaling",
            ["favour"] = "favor",
            ["favourable"] = "favorable",
            ["favoured"] = "favored",
            ["favouring"] = "favoring",
            ["favourite"] = "favorite",
            ["favourites"] = "favorites",
            ["favourless"] = "favorless",
            ["favours"] = "favors",
            ["finalisation"] = "finalization",
            ["finalisations"] = "finalizations",
            ["finalise"] = "finalize",
            ["finalised"] = "finalized",
            ["finaliser"] = "finalizer",
            ["finalisers"] = "finalizers",
            ["finalises"] = "finalizes",
            ["finalising"] = "finalizing",
            ["flavour"] = "flavor",
            ["flavoured"] = "flavored",
            ["flavourful"] = "flavorful",
            ["flavouring"] = "flavoring",
            ["flavourless"] = "flavorless",
            ["flavours"] = "flavors",
            ["fuelled"] = "fueled",
            ["fuellers"] = "fuelers",
            ["fuelling"] = "fueling",
            ["fulfil"] = "fulfill",
            ["fulfils"] = "fulfills",
            ["grey"] = "gray",
            ["greyed"] = "grayed",
            ["greys"] = "grays",
            ["harbour"] = "harbor",
            ["harboured"] = "harbored",
            ["harbouring"] = "harboring",
            ["harbours"] = "harbors",
            ["honour"] = "honor",
            ["honourable"] = "honorable",
            ["honoured"] = "honored",
            ["honouring"] = "honoring",
            ["honours"] = "honors",
            ["humour"] = "humor",
            ["humoural"] = "humoral",
            ["humoured"] = "humored",
            ["humourful"] = "humorful",
            ["humouring"] = "humoring",
            ["humourless"] = "humorless",
            ["humours"] = "humors",
            ["initialisation"] = "initialization",
            ["initialisations"] = "initializations",
            ["initialise"] = "initialize",
            ["initialised"] = "initialized",
            ["initialiser"] = "initializer",
            ["initialisers"] = "initializers",
            ["initialises"] = "initializes",
            ["initialising"] = "initializing",
            ["judgement"] = "judgment",
            ["labelled"] = "labeled",
            ["labeller"] = "labeler",
            ["labellers"] = "labelers",
            ["labelling"] = "labeling",
            ["labour"] = "labor",
            ["laboured"] = "labored",
            ["labouring"] = "laboring",
            ["labours"] = "labors",
            ["learnt"] = "learned",
            ["levelled"] = "leveled",
            ["levellers"] = "levelers",
            ["levelling"] = "leveling",
            ["licence"] = "license",
            ["licences"] = "licenses",
            ["localisation"] = "localization",
            ["localisations"] = "localizations",
            ["localise"] = "localize",
            ["localised"] = "localized",
            ["localiser"] = "localizer",
            ["localisers"] = "localizers",
            ["localises"] = "localizes",
            ["localising"] = "localizing",
            ["materialisation"] = "materialization",
            ["materialisations"] = "materializations",
            ["materialise"] = "materialize",
            ["materialised"] = "materialized",
            ["materialiser"] = "materializer",
            ["materialisers"] = "materializers",
            ["materialises"] = "materializes",
            ["materialising"] = "materializing",
            ["maximisation"] = "maximization",
            ["maximisations"] = "maximizations",
            ["maximise"] = "maximize",
            ["maximised"] = "maximized",
            ["maximiser"] = "maximizer",
            ["maximisers"] = "maximizers",
            ["maximises"] = "maximizes",
            ["maximising"] = "maximizing",
            ["memorisation"] = "memorization",
            ["memorisations"] = "memorizations",
            ["memorise"] = "memorize",
            ["memorised"] = "memorized",
            ["memoriser"] = "memorizer",
            ["memorisers"] = "memorizers",
            ["memorises"] = "memorizes",
            ["memorising"] = "memorizing",
            ["metre"] = "meter",
            ["metres"] = "meters",
            ["minimisation"] = "minimization",
            ["minimisations"] = "minimizations",
            ["minimise"] = "minimize",
            ["minimised"] = "minimized",
            ["minimiser"] = "minimizer",
            ["minimisers"] = "minimizers",
            ["minimises"] = "minimizes",
            ["minimising"] = "minimizing",
            ["modelled"] = "modeled",
            ["modelling"] = "modeling",
            ["modernisation"] = "modernization",
            ["modernisations"] = "modernizations",
            ["modernise"] = "modernize",
            ["modernised"] = "modernized",
            ["moderniser"] = "modernizer",
            ["modernisers"] = "modernizers",
            ["modernises"] = "modernizes",
            ["modernising"] = "modernizing",
            ["neighbour"] = "neighbor",
            ["neighboured"] = "neighbored",
            ["neighbouring"] = "neighboring",
            ["neighbours"] = "neighbors",
            ["normalisation"] = "normalization",
            ["normalisations"] = "normalizations",
            ["normalise"] = "normalize",
            ["normalised"] = "normalized",
            ["normaliser"] = "normalizer",
            ["normalisers"] = "normalizers",
            ["normalises"] = "normalizes",
            ["normalising"] = "normalizing",
            ["offence"] = "offense",
            ["optimisation"] = "optimization",
            ["optimisations"] = "optimizations",
            ["optimise"] = "optimize",
            ["optimised"] = "optimized",
            ["optimiser"] = "optimizer",
            ["optimisers"] = "optimizers",
            ["optimises"] = "optimizes",
            ["optimising"] = "optimizing",
            ["organisation"] = "organization",
            ["organisations"] = "organizations",
            ["organise"] = "organize",
            ["organised"] = "organized",
            ["organiser"] = "organizer",
            ["organisers"] = "organizers",
            ["organises"] = "organizes",
            ["organising"] = "organizing",
            ["panelled"] = "paneled",
            ["panelling"] = "paneling",
            ["paralyse"] = "paralyze",
            ["parameterisation"] = "parameterization",
            ["parameterisations"] = "parameterizations",
            ["parameterise"] = "parameterize",
            ["parameterised"] = "parameterized",
            ["parameteriser"] = "parameterizer",
            ["parameterisers"] = "parameterizers",
            ["parameterises"] = "parameterizes",
            ["parameterising"] = "parameterizing",
            ["personalisation"] = "personalization",
            ["personalise"] = "personalize",
            ["personalised"] = "personalized",
            ["personaliser"] = "personalizer",
            ["personalisers"] = "personalizers",
            ["personalises"] = "personalizes",
            ["personalising"] = "personalizing",
            ["practise"] = "practice",
            ["practised"] = "practiced",
            ["pretence"] = "pretense",
            ["prioritisation"] = "prioritization",
            ["prioritise"] = "prioritize",
            ["prioritised"] = "prioritized",
            ["prioritises"] = "prioritizes",
            ["prioritising"] = "prioritizing",
            ["programme"] = "program",
            ["programmes"] = "programs",
            ["queueing"] = "queuing",
            ["recognise"] = "recognize",
            ["recognised"] = "recognized",
            ["recogniser"] = "recognizer",
            ["recognisers"] = "recognizers",
            ["recognises"] = "recognizes",
            ["recognising"] = "recognizing",
            ["rumour"] = "rumor",
            ["rumoured"] = "rumored",
            ["rumouring"] = "rumoring",
            ["rumours"] = "rumors",
            ["sanitisation"] = "sanitization",
            ["sanitisations"] = "sanitizations",
            ["sanitise"] = "sanitize",
            ["sanitised"] = "sanitized",
            ["sanitiser"] = "sanitizer",
            ["sanitisers"] = "sanitizers",
            ["sanitises"] = "sanitizes",
            ["sanitising"] = "sanitizing",
            ["sceptical"] = "skeptical",
            ["serialisation"] = "serialization",
            ["serialisations"] = "serializations",
            ["serialise"] = "serialize",
            ["serialised"] = "serialized",
            ["serialiser"] = "serializer",
            ["serialisers"] = "serializers",
            ["serialises"] = "serializes",
            ["serialising"] = "serializing",
            ["signalled"] = "signaled",
            ["signallers"] = "signalers",
            ["signalling"] = "signaling",
            ["specialisation"] = "specialization",
            ["specialisations"] = "specializations",
            ["specialise"] = "specialize",
            ["specialised"] = "specialized",
            ["specialiser"] = "specializer",
            ["specialisers"] = "specializers",
            ["specialises"] = "specializes",
            ["specialising"] = "specializing",
            ["spelt"] = "spelled",
            ["stabilisation"] = "stabilization",
            ["stabilisations"] = "stabilizations",
            ["stabilise"] = "stabilize",
            ["stabilised"] = "stabilized",
            ["stabiliser"] = "stabilizer",
            ["stabilisers"] = "stabilizers",
            ["stabilises"] = "stabilizes",
            ["stabilising"] = "stabilizing",
            ["standardisation"] = "standardization",
            ["standardisations"] = "standardizations",
            ["standardise"] = "standardize",
            ["standardised"] = "standardized",
            ["standardiser"] = "standardizer",
            ["standardisers"] = "standardizers",
            ["standardises"] = "standardizes",
            ["standardising"] = "standardizing",
            ["summarisation"] = "summarization",
            ["summarisations"] = "summarizations",
            ["summarise"] = "summarize",
            ["summarised"] = "summarized",
            ["summariser"] = "summarizer",
            ["summarisers"] = "summarizers",
            ["summarises"] = "summarizes",
            ["summarising"] = "summarizing",
            ["symbolisation"] = "symbolization",
            ["symbolisations"] = "symbolizations",
            ["symbolise"] = "symbolize",
            ["symbolised"] = "symbolized",
            ["symboliser"] = "symbolizer",
            ["symbolisers"] = "symbolizers",
            ["symbolises"] = "symbolizes",
            ["symbolising"] = "symbolizing",
            ["synchronisation"] = "synchronization",
            ["synchronisations"] = "synchronizations",
            ["synchronise"] = "synchronize",
            ["synchronised"] = "synchronized",
            ["synchroniser"] = "synchronizer",
            ["synchronisers"] = "synchronizers",
            ["synchronises"] = "synchronizes",
            ["synchronising"] = "synchronizing",
            ["tokenisation"] = "tokenization",
            ["tokenisations"] = "tokenizations",
            ["tokenise"] = "tokenize",
            ["tokenised"] = "tokenized",
            ["tokeniser"] = "tokenizer",
            ["tokenisers"] = "tokenizers",
            ["tokenises"] = "tokenizes",
            ["tokenising"] = "tokenizing",
            ["totalled"] = "totaled",
            ["totalling"] = "totaling",
            ["travelled"] = "traveled",
            ["traveller"] = "traveler",
            ["travelling"] = "traveling",
            ["tunnelled"] = "tunneled",
            ["tunnelling"] = "tunneling",
            ["tyre"] = "tire",
            ["utilisation"] = "utilization",
            ["utilisations"] = "utilizations",
            ["utilise"] = "utilize",
            ["utilised"] = "utilized",
            ["utiliser"] = "utilizer",
            ["utilisers"] = "utilizers",
            ["utilises"] = "utilizes",
            ["utilising"] = "utilizing",
            ["virtualisation"] = "virtualization",
            ["virtualisations"] = "virtualizations",
            ["virtualise"] = "virtualize",
            ["virtualised"] = "virtualized",
            ["virtualiser"] = "virtualizer",
            ["virtualisers"] = "virtualizers",
            ["virtualises"] = "virtualizes",
            ["virtualising"] = "virtualizing",
            ["visualisation"] = "visualization",
            ["visualisations"] = "visualizations",
            ["visualise"] = "visualize",
            ["visualised"] = "visualized",
            ["visualiser"] = "visualizer",
            ["visualisers"] = "visualizers",
            ["visualises"] = "visualizes",
            ["visualising"] = "visualizing",
            ["whilst"] = "while",
        };

        public static bool Covers(string relative)
        {
            return _extensions.Any(e => relative.EndsWith(e, StringComparison.OrdinalIgnoreCase)) &&
                   !_skippedFiles.Contains(relative, StringComparer.OrdinalIgnoreCase) &&
                   !relative.Contains("/bin/", StringComparison.Ordinal) &&
                   !relative.Contains("/obj/", StringComparison.Ordinal);
        }

        public static bool IsKnown(string word) => _american.ContainsKey(word);

        public static IReadOnlyDictionary<string, string> Entries => _american;

        public static IEnumerable<string> SplitWords(string token) => CamelPart().Matches(token).Select(m => m.Value);

        public static IEnumerable<StyleFinding> Check(string file, string text)
        {
            foreach ((int index, string british, string american, bool prose) in Matches(file, text))
            {
                string message = prose
                    ? $"use American '{american}' for '{british}'"
                    : $"rename '{british}' to '{american}' by hand unless it is a saved, registry, API or resource name";
                yield return new StyleFinding(file, StyleRunner.LineOf(text, index), "spelling", message);
            }
        }

        public static string Fix(string file, string text) => Covers(file) ? StyleRunner.Apply(text, Matches(file, text).Where(m => m.Prose).Select(m => new StyleEdit(m.Index, m.British.Length, m.American))) : text;

        private static IEnumerable<(int Index, string British, string American, bool Prose)> Matches(string file, string text)
        {
            List<(int Start, int End)> prose = ProseRanges(file, text);
            foreach (Match token in Word().Matches(text))
            {
                // Platform constants such as ERROR_CANCELLED keep their names
                if (token.Value.All(c => !char.IsLower(c)))
                {
                    continue;
                }

                foreach (Match part in CamelPart().Matches(token.Value))
                {
                    if (_american.TryGetValue(part.Value.ToLowerInvariant(), out string american))
                    {
                        int index = token.Index + part.Index;
                        yield return (index, part.Value, MatchCase(part.Value, american), prose.Any(r => index >= r.Start && index < r.End));
                    }
                }
            }
        }

        public static IEnumerable<(int Start, int Length, string Text)> ProseText(string file, string text)
        {
            if (!MarkdownStyle.Covers(file))
            {
                return ProseRanges(file, text).Select(r => (r.Start, r.End - r.Start, text[r.Start..r.End]));
            }

            // A license text is quoted as it is, while other text blocks, such as a file tree, are prose
            bool quotesLicenses = file.EndsWith("THIRD-PARTY-LICENSES.md", StringComparison.OrdinalIgnoreCase);
            // A code span or a link target is part of one list item, whatever it contains
            string masked = MarkdownCode().Replace(text, m =>
            {
                if (!quotesLicenses &&
                    m.Value.TrimStart(' ', '\t', '`', '~').StartsWith("text", StringComparison.Ordinal) &&
                    m.Value.Contains('\n', StringComparison.Ordinal))
                {
                    return m.Value;
                }

                return new string(m.Value.Contains('\n', StringComparison.Ordinal) ? '\n' : 'x', m.Length);
            });
            masked = LinkTarget().Replace(masked, m => new string('x', m.Length));
            // Text in parentheses is read on its own, and as part of one item in the sentence around it
            return
            [
                (0, text.Length, Parenthesized().Replace(masked, m => new string('x', m.Length))),
                .. Parenthesized().Matches(masked).Select(m => (m.Index + 1, m.Length - 2, m.Value[1..^1]))
            ];
        }

        private static List<(int Start, int End)> ProseRanges(string file, string text)
        {
            string extension = System.IO.Path.GetExtension(file).ToLowerInvariant();
            // Code spans name identifiers as they are
            if (extension is ".md")
            {
                List<(int Start, int End)> ranges = [];
                int start = 0;
                foreach (Match code in MarkdownCode().Matches(text))
                {
                    ranges.Add((start, code.Index));
                    start = code.Index + code.Length;
                }

                ranges.Add((start, text.Length));
                return ranges;
            }

            // Strings match first so a comment marker inside one is ignored
            Regex comments = extension switch
            {
                ".cs" or ".h" or ".cpp" => CComments(),
                ".xaml" or ".config" or ".csproj" or ".props" => XmlComments(),
                ".ps1" => PowerShellComments(),
                ".py" or ".yml" or ".txt" => HashComments(),
                ".iss" => IssComments(),
                _ => null,
            };
            return comments == null ? [] : [.. comments.Matches(text).Where(m => m.Groups["comment"].Success).Select(m => (m.Index, m.Index + m.Length))];
        }

        private static string MatchCase(string original, string replacement)
        {
            if (original.All(c => !char.IsLetter(c) || char.IsUpper(c)) && original.Length > 1)
            {
                return replacement.ToUpperInvariant();
            }

            return char.IsUpper(original[0]) ? char.ToUpperInvariant(replacement[0]) + replacement[1..] : replacement;
        }

        [GeneratedRegex(@"\w*R""(?<raw>[^\s()\\]*)\([\s\S]*?\)\k<raw>""|""{3,}[\s\S]*?""{3,}|(?:\$@|@\$?)""(?:""""|[^""])*""|""(?:\\.|[^""\\\n])*""|'(?:\\.|[^'\\\n])*'|(?<comment>//[^\n]*|/\*[\s\S]*?\*/)")]
        private static partial Regex CComments();

        [GeneratedRegex(@"(?<comment><!--[\s\S]*?-->)")]
        private static partial Regex XmlComments();

        [GeneratedRegex(@"@""[\s\S]*?\n""@|@'[\s\S]*?\n'@|""(?:`.|[^""`\n])*""|'[^'\n]*'|(?<comment><#[\s\S]*?#>|\#[^\n]*)")]
        private static partial Regex PowerShellComments();

        [GeneratedRegex(@"""""""[\s\S]*?""""""|'''[\s\S]*?'''|""(?:\\.|[^""\\\n])*""|'(?:\\.|[^'\\\n])*'|(?<comment>\#[^\n]*)")]
        private static partial Regex HashComments();

        [GeneratedRegex(@"""[^""\n]*""|(?<comment>(?m:^\s*;[^\n]*)|//[^\n]*)")]
        private static partial Regex IssComments();

        [GeneratedRegex(@"(?m:^[ \t]*(```|~~~)[\s\S]*?^[ \t]*\1[^\n]*)|`[^`\n]+`")]
        private static partial Regex MarkdownCode();

        [GeneratedRegex(@"(?<=\])\([^()\s]*\)")]
        private static partial Regex LinkTarget();

        [GeneratedRegex(@"\([^()\r\n]*\)")]
        private static partial Regex Parenthesized();

        [GeneratedRegex(@"[A-Za-z0-9_]+")]
        private static partial Regex Word();

        [GeneratedRegex(@"[A-Z]{2,}(?![a-z])|[A-Z]?[a-z]+")]
        private static partial Regex CamelPart();
    }
}
