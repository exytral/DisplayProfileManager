using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using DisplayProfileManager.SourceStyle;

namespace DisplayProfileManager.Tests.SourceLayout
{
    [TestClass]
    public class SourceLayoutTests
    {
        [TestMethod]
        [TestCategory("Style")]
        public void Repository_FollowsSourceStyle()
        {
            var findings = StyleRunner.Check(StyleRunner.FindRepoRoot(AppContext.BaseDirectory));
            if (findings.Count > 0)
            {
                Assert.Fail($"{findings.Count} style finding(s); run `dotnet run --project tools/Style -- fix`, then fix the rest by hand (styles/SOURCE.md):{Environment.NewLine}{string.Join(Environment.NewLine, findings)}");
            }
        }

        [TestMethod]
        [TestCategory("Style")]
        [DataRow("class C\n{\n    int a;\n    int b;\n\n    void M()\n    {\n    }\n}\n", 0)]
        [DataRow("class C\n{\n    int a;\n    void M()\n    {\n    }\n}\n", 1)]
        [DataRow("class C\n{\n    void M()\n    {\n    }\n    int a;\n}\n", 1)]
        [DataRow("class C\n{\n    int a;\n\n    // Note\n    void M()\n    {\n    }\n}\n", 0)]
        [DataRow("class C\n{\n    int a;\n#if DEBUG\n    void M()\n    {\n    }\n#endif\n}\n", 0)]
        [DataRow("class C\n{\n    [A]\n    int a;\n    [A]\n    int b;\n}\n", 0)]
        [DataRow("using System;\nnamespace N\n{\n}\n", 1)]
        [DataRow("using System;\n\n\nnamespace N\n{\n}\n", 1)]
        [DataRow("using System;\n\nnamespace N\n{\n}\n", 0)]
        [DataRow("class C\n{\n    void M()\n    {\n        System.Action a = () =>\n        {\n        };\n    }\n}\n", 0)]
        [DataRow("class C\n{\n    int a;\n\n}\n", 1)]
        [DataRow("class C\n{\n\n    int a;\n}\n", 1)]
        [DataRow("\nclass C { }\n", 1)]
        public void Check_ReportsBlankLineLayout(string source, int expected) => Assert.HasCount(expected, Findings("Sample.cs", source, "blank-lines"));

        [TestMethod]
        [TestCategory("Style")]
        [DataRow(40, false)]
        [DataRow(80, true)]
        public void Fix_SplitsListsPastTheWidth(int length, bool split)
        {
            string one = new('a', length);
            string two = new('b', length);
            string source = $"class C\n{{\n    void M(int {one}, int {two})\n    {{\n        N();\n        N();\n    }}\n}}\n";
            string expected = split ? source.Replace($"(int {one}, int {two})", $"(\n        int {one},\n        int {two})") : source;
            Assert.AreEqual(expected, CSharpStyle.Fix("Sample.cs", source));
            Assert.AreEqual(expected, CSharpStyle.Fix("Sample.cs", expected));
        }

        [TestMethod]
        [TestCategory("Style")]
        [DataRow("[\"{0}\", \"{1}\"]", "\n    [\n        \"{0}\",\n        \"{1}\"\n    ]")]
        [DataRow("[(\"{0}\", 1), (\"{1}\", 2)]", "\n    [\n        (\"{0}\", 1),\n        (\"{1}\", 2)\n    ]")]
        [DataRow("[new(\"{0}\", 1), new(\"{1}\", 2)]", "\n    [\n        new(\"{0}\", 1),\n        new(\"{1}\", 2)\n    ]")]
        [DataRow("[A.{0}, B.{1}]", "\n    [\n        A.{0},\n        B.{1}\n    ]")]
        [DataRow("[A.{0} /* note */, B.{1}]", "[A.{0} /* note */, B.{1}]")]
        [DataRow("/* note */ [A.{0}, B.{1}]", "/* note */ [A.{0}, B.{1}]")]
        [DataRow("A ?? {0} ?? {1}", "A\n        ?? {0}\n        ?? {1}")]
        [DataRow("A switch {{ 1 => {0}, _ => {1} }}", "A switch\n    {{\n        1 => {0},\n        _ => {1}\n    }}")]
        [DataRow("A is {{ {0}: 1, {1}: 2 }}", "A is\n    {{\n        {0}: 1,\n        {1}: 2\n    }}")]
        public void Fix_SplitsWideValues(string value, string expected)
        {
            string one = new('a', 80);
            string two = new('b', 80);
            string fixedSource = CSharpStyle.Fix("Sample.cs", $"class C\n{{\n    static readonly object V = {string.Format(value, one, two)};\n}}\n");
            StringAssert.Contains(fixedSource.Replace("V =\n", "V = \n"), $"V = {string.Format(expected, one, two)};");
            Assert.AreEqual(fixedSource, CSharpStyle.Fix("Sample.cs", fixedSource));
        }

        [TestMethod]
        [TestCategory("Style")]
        public void Fix_SplitsShortListsBesideASplitSibling()
        {
            string wide = new('w', 160);
            string source = $"class C\n{{\n    static extern int A(int a, int b, int c);\n    static extern int B(int d, int {wide});\n    static extern int D(int e);\n}}\n";
            string fixedSource = CSharpStyle.Fix("Sample.cs", source);
            StringAssert.Contains(fixedSource, "A(\n        int a,\n        int b,\n        int c);");
            StringAssert.Contains(fixedSource, "D(int e);");
            Assert.AreEqual(fixedSource, CSharpStyle.Fix("Sample.cs", fixedSource));
        }

        [TestMethod]
        [TestCategory("Style")]
        [DataRow(" { return 1; }")]
        [DataRow("\n    {\n        N();\n        return 1;\n    }")]
        public void Fix_KeepsArrowOverloadsOnOneLine(string body)
        {
            string wide = new('w', 140);
            string source = $"class C\n{{\n    int M(int a, int {wide}){body}\n\n    int M(int a, int b, string c) => N(a, b, c);\n}}\n";
            string fixedSource = CSharpStyle.Fix("Sample.cs", source);
            StringAssert.Contains(fixedSource, "    int M(int a, int b, string c) => N(a, b, c);\n");
            Assert.AreEqual(fixedSource, CSharpStyle.Fix("Sample.cs", fixedSource));
            Assert.IsEmpty(Findings("Sample.cs", fixedSource, "arrow"));
            Assert.IsEmpty(Findings("Sample.cs", fixedSource, "width"));
        }

        [TestMethod]
        [TestCategory("Style")]
        [DataRow("object x = new P(1, 2) { A = 1, WIDE = 2 };", "object x = new P(1, 2)\n    {\n        A = 1,\n        WIDE = 2\n    };")]
        [DataRow("bool x = y is A or WIDE;", "bool x = y is A or\n                  WIDE;")]
        [DataRow("async ValueTask M() => await N(WIDE);", "async ValueTask M()\n    {\n        await N(WIDE);\n    }")]
        [DataRow("int X => throw new E(WIDE);", "get\n        {\n            throw new E(WIDE);\n        }")]
        [DataRow("Action<int> x = i => { M(i); WIDE(i); };", "Action<int> x = i =>\n    {\n        M(i);\n        WIDE(i);\n    };")]
        public void Fix_SplitsWideCodeByStructure(string member, string expected)
        {
            string wide = new('w', 250);
            string source = $"class C\n{{\n    {member.Replace("WIDE", wide, StringComparison.Ordinal)}\n}}\n";
            string fixedSource = CSharpStyle.Fix("Sample.cs", source);
            StringAssert.Contains(fixedSource, expected.Replace("WIDE", wide, StringComparison.Ordinal));
            Assert.AreEqual(fixedSource, CSharpStyle.Fix("Sample.cs", fixedSource));
        }

        [TestMethod]
        [TestCategory("Style")]
        [DataRow(250, true)]
        [DataRow(251, false)]
        public void Fix_KeepsArrowMembersToTheirOwnWidth(int width, bool arrow)
        {
            string one = new('a', 100);
            string two = new('b', width - "    int M(int x) => N(, );".Length - one.Length);
            string line = $"class C\n{{\n    int M(int x) => N({one}, {two});\n}}\n";
            string block = $"class C\n{{\n    int M(int x)\n    {{\n        return N(\n            {one},\n            {two});\n    }}\n}}\n";
            Assert.AreEqual(arrow ? line : block, CSharpStyle.Fix("Sample.cs", line));
            Assert.AreEqual(arrow ? line : block, CSharpStyle.Fix("Sample.cs", block));
        }

        [TestMethod]
        [TestCategory("Style")]
        [DataRow("void M(int a, int b,\n        int c)", "void M(int a, int b, int c)")]
        [DataRow("C() : this(1)\n    {\n    }", "C() : this(1) { }")]
        public void Fix_SettlesPartialSplitsAndEmptyBodies(string member, string expected)
        {
            string tail = member.EndsWith('}') ? string.Empty : "\n    {\n        N();\n        N();\n    }";
            Assert.AreEqual($"class C\n{{\n    {expected}{tail}\n}}\n", CSharpStyle.Fix("Sample.cs", $"class C\n{{\n    {member}{tail}\n}}\n"));
        }

        [TestMethod]
        [TestCategory("Style")]
        [DataRow("_logger.Info(ok ? \"Done.\" : $\"{a} failed.\")", 2)]
        [DataRow("_logger.Info(\"Done.\")", 1)]
        [DataRow("_logger.Info($\"Done {x}.\")", 1)]
        [DataRow("_logger.Info(\"Working...\")", 0)]
        [DataRow("throw new InvalidOperationException(\"Bad.\")", 1)]
        [DataRow("Show(\"Done.\")", 0)]
        public void Check_ReportsMessagePeriods(string statement, int expected) => Assert.HasCount(expected, Findings("Sample.cs", $"class C\n{{\n    void M()\n    {{\n        {statement};\n        N();\n    }}\n}}\n", "message-period"));

        [TestMethod]
        [TestCategory("Style")]
        [DataRow("class C\n{\n    int M() => 1;\n}\n", 0)]
        [DataRow("class C\n{\n    int M() =>\n        1;\n}\n", 1)]
        [DataRow("class C\n{\n    int P\n    {\n        get =>\n            1;\n    }\n}\n", 1)]
        public void Check_ReportsWrappedArrowMembers(string source, int expected) => Assert.HasCount(expected, Findings("Sample.cs", source, "arrow"));

        [TestMethod]
        [TestCategory("Style")]
        [DataRow("class C\n{\n    int a;\n\n    // Why\n    void M()\n    {\n        Call();\n        Call();\n    }\n}\n", 1)]
        [DataRow("class C\n{\n    // Why\n    int M() => 1;\n}\n", 1)]
        [DataRow("class C\n{\n    // Why\n\n    #region R\n\n    int a;\n\n    #endregion\n}\n", 1)]
        [DataRow("class C\n{\n    // Group\n    int A() => 1;\n    int B() => 2;\n}\n", 0)]
        [DataRow("// Adapted from Sample (MIT)\nclass C\n{\n}\n", 1)]
        public void Check_ReportsHeadingComments(string source, int expected) => Assert.HasCount(expected, Findings("Sample.cs", source, "comment-placement"));

        [TestMethod]
        [TestCategory("Style")]
        [DataRow("class C\n{\n    int a; // Why\n}\n", 0)]
        [DataRow("class C\n{\n    int a; // Why.\n}\n", 1)]
        [DataRow("class C\n{\n    int a; // Why. Because\n}\n", 1)]
        [DataRow("class C\n{\n    // Why\n    // Because\n    int a;\n}\n", 1)]
        public void Check_ReportsCommentText(string source, int expected) => Assert.HasCount(expected, Findings("Sample.cs", source, "comment-text"));

        [TestMethod]
        [TestCategory("Style")]
        [DataRow("return a &&\n       b;\n", 0)]
        [DataRow("return a\n    && b;\n", 1)]
        [DataRow("return a &&\n    b;\n", 1)]
        [DataRow("return x ? a &&\n           b : c;\n", 0)]
        [DataRow("return x ? a &&\n       b : c;\n", 1)]
        [DataRow("if (x) foo() &&\n       bar();\n", 0)]
        [DataRow("if constexpr (x) foo() &&\n                 bar();\n", 0)]
        [DataRow("else foo() &&\n     bar();\n", 0)]
        [DataRow("throw a &&\n      b;\n", 0)]
        [DataRow("bool ok = std::is_same_v<A, B> &&\n          c;\n", 0)]
        [DataRow("bool ok = a && std::is_same_v<A, f<B, C>> &&\n          c;\n", 0)]
        [DataRow("bool ok = a < b &&\n          c > d;\n", 0)]
        [DataRow("int n = 1'000;\nbool ok = a &&\n    b;\nchar c = 'x';\n", 1)]
        [DataRow("bool ok = R\"(a\nb)\" == a &&\n          b;\n", 0)]
        [DataRow("if (!(a ||\n      b)) return;\n", 0)]
        [DataRow("if (!(a ||\n    b)) return;\n", 1)]
        [DataRow("Check(R\"(()\" == a &&\n      b, c ||\n         d);\n", 0)]
        [DataRow("// Why\nint a;\n", 0)]
        [DataRow("// Why.\nint a;\n", 1)]
        [DataRow("// Why\n// Because\nint a;\n", 1)]
        [DataRow("void F()\n{\n}\n", 0)]
        [DataRow("void F() const {\n}\n", 1)]
        [DataRow("namespace {\n}\n", 1)]
        [DataRow("extern \"C\" {\n}\n", 1)]
        [DataRow("if (a) {\n} else {\n}\n", 2)]
        [DataRow("int a[] = {\n    1};\n", 0)]
        public void Check_ReportsNativeStyle(string source, int expected) => Assert.HasCount(expected, NativeStyle.Check("Sample.cpp", source));

        [TestMethod]
        [TestCategory("Style")]
        public void Fix_AlignsLogicalOperators()
        {
            string a = new('a', 120);
            string b = new('b', 120);
            string source = $"class C\n{{\n    bool M()\n    {{\n        return {a}\n            && ({b}\n                || {a});\n    }}\n}}\n";
            string expected = $"class C\n{{\n    bool M()\n    {{\n        return {a} &&\n               ({b} ||\n                {a});\n    }}\n}}\n";
            Assert.AreEqual(expected, CSharpStyle.Fix("Sample.cs", source));
        }

        [TestMethod]
        [TestCategory("Style")]
        [DataRow("DisplayProfileManager.Tests/T.cs", "class T\n{\n    string s = \"Desk\";\n}\n", 1)]
        [DataRow("DisplayProfileManager.Tests/T.cs", "class T\n{\n    string s = \"Profile A\";\n}\n", 0)]
        [DataRow("DisplayProfileManager/T.cs", "class T\n{\n    string s = \"Desk\";\n}\n", 0)]
        [DataRow("DisplayProfileManager.Tests/T.cs", "class Issue123Tests\n{\n}\n", 1)]
        public void Check_ReportsTestNamingAndFixtures(string file, string source, int expected) => Assert.HasCount(expected, Findings(file, source, null).Where(f => f.Rule is "fixture" or "tests"));

        [TestMethod]
        [TestCategory("Style")]
        [DataRow("class C\n{\n    void M()\n    {\n        Call(1,\n            2);\n        Call(3);\n    }\n}\n", "class C\n{\n    void M()\n    {\n        Call(1, 2);\n        Call(3);\n    }\n}\n")]
        [DataRow("class C\n{\n    int M()\n    {\n        return 1;\n    }\n}\n", "class C\n{\n    int M() => 1;\n}\n")]
        [DataRow("class C\n{\n    int M(bool b)\n    {\n        if (b) return 1;\n\n        return 2;\n    }\n}\n", "class C\n{\n    int M(bool b)\n    {\n        if (b)\n        {\n            return 1;\n        }\n\n        return 2;\n    }\n}\n")]
        [DataRow("class C\n{\n    void M(bool b)\n    {\n        if (b)\n            return;\n\n        Call();\n    }\n}\n", "class C\n{\n    void M(bool b)\n    {\n        if (b) return;\n\n        Call();\n    }\n}\n")]
        [DataRow("class C\n{\n    int a;\n\n    // Why\n    void M()\n    {\n        Call();\n        Call();\n    }\n}\n", "class C\n{\n    int a;\n\n    void M()\n    {\n        // Why\n        Call();\n        Call();\n    }\n}\n")]
        public void Fix_RewritesSource(string source, string expected) => Assert.AreEqual(expected, CSharpStyle.Fix("Sample.cs", source));

        [TestMethod]
        [TestCategory("Style")]
        public void Fix_UpdatesTestAttributes()
        {
            const string source = "class T\n{\n    [DataTestMethod]\n    public void M()\n    {\n    }\n}\n";
            Assert.AreEqual(
                "class T\n{\n    [TestMethod]\n    [TestCategory(\"Unit\")]\n    public void M() { }\n}\n",
                CSharpStyle.Fix("DisplayProfileManager.Tests/T.cs", source));
        }

        [TestMethod]
        [TestCategory("Style")]
        [DataRow("<Grid A=\"1\"\n   B=\"2\" />", "<Grid A=\"1\"\n      B=\"2\" />")]
        [DataRow("<Grid A=\"1\"\n      B=\"2\" />", "<Grid A=\"1\"\n      B=\"2\" />")]
        [DataRow("<!-- <Grid A=\"1\"\n   B=\"2\" /> -->", "<!-- <Grid A=\"1\"\n   B=\"2\" /> -->")]
        public void Fix_AlignsXamlAttributes(string source, string expected) => Assert.AreEqual(expected, XamlStyle.Fix(source));

        [TestMethod]
        [TestCategory("Style")]
        [DataRow("README.md", "Colour and behaviour", "Color and behavior")]
        [DataRow("Sample.cs", "bool isCancelled = Normalise(); // Normalise the colour", "bool isCancelled = Normalise(); // Normalize the color")]
        [DataRow("Sample.cs", "string s = \"colour\"; /* colour */", "string s = \"colour\"; /* color */")]
        [DataRow("Sample.xaml", "<!-- Colour --><Grid Tag=\"Colour\" />", "<!-- Color --><Grid Tag=\"Colour\" />")]
        [DataRow("Sample.ps1", "$colour = 1 # colour", "$colour = 1 # color")]
        [DataRow("Sample.ps1", "$s = \"a`\" # colour\"", "$s = \"a`\" # colour\"")]
        [DataRow("Sample.ps1", "@\"\n# colour\n\"@ # colour", "@\"\n# colour\n\"@ # color")]
        [DataRow("Sample.cs", "string s = @\"C:\\\"; // colour", "string s = @\"C:\\\"; // color")]
        [DataRow("Sample.cs", "string s = @$\"C:\\{x}\\\"; // colour", "string s = @$\"C:\\{x}\\\"; // color")]
        [DataRow("README.md", "Colour of `isColour` and\n```\ncolour\n```", "Color of `isColour` and\n```\ncolour\n```")]
        [DataRow("Sample.cpp", "return ERROR_CANCELLED;", "return ERROR_CANCELLED;")]
        [DataRow("LICENSE", "colour", "colour")]
        public void Fix_UsesAmericanSpelling(string file, string source, string expected) => Assert.AreEqual(expected, Spelling.Fix(file, source));

        [TestMethod]
        [TestCategory("Style")]
        [DataRow("README.md", "Sets color, audio and scripts.", 1)]
        [DataRow("README.md", "Sets color, audio, and scripts.", 0)]
        [DataRow("README.md", "Sets `A`, `B` or `C`.", 1)]
        [DataRow("README.md", "Uses backgrounds, foregrounds, accents and focus.", 1)]
        [DataRow("README.md", "Sets color, maximum and variable refresh rate, and scripts.", 0)]
        [DataRow("README.md", "With no profile, close and reopen the app.", 0)]
        [DataRow("README.md", "It opens the list, which shows names and icons.", 0)]
        [DataRow("README.md", "```\na, b and c\n```", 0)]
        [DataRow("README.md", "```text\nAudio/  Models, service and store\n```", 1)]
        [DataRow("README.md", "- Tree:\n  ~~~text\n  Audio/  Models, service and store\n  ~~~", 1)]
        [DataRow("README.md", "Stores settings (resolution, scaling and color) for each display.", 1)]
        [DataRow("README.md", "Compares packages, actions and Python with their latest stable releases, and the SDK with its source.", 1)]
        [DataRow("README.md", "Thanks for [one](https://a.b/c) (mouse), [two](https://a.b/d) (audio) and the [third](https://a.b/e).", 1)]
        [DataRow("Sample.cs", "string s = \"a, b and c\"; // Color, audio and scripts", 1)]
        [DataRow("CHANGELOG.md", "## [2.1.0]\nAdds a, b and c.\n## [2.0.0]\nAdds a, b and c.\n", 1)]
        [DataRow("LICENSE", "a, b and c", 0)]
        public void Check_ReportsMissingSerialCommas(string file, string source, int expected) => Assert.HasCount(expected, SerialComma.Check(file, source).ToArray());

        [TestMethod]
        [TestCategory("Style")]
        [DataRow("README.md", "Start DPM first.", 1)]
        [DataRow("README.md", "Uses the DPM-Tests folder.", 1)]
        [DataRow("README.md", "DPM Theme Builder and DPM Shortcut Builder", 0)]
        [DataRow("README.md", "Start DPM\nTheme Builder", 0)]
        [DataRow("README.md", "Uses `DPM` and `DPM_IpcPipe`.", 0)]
        [DataRow("README.md", "[x](https://example.com/DPM)", 0)]
        [DataRow("README.md", "~~~\nDPM\n~~~", 0)]
        [DataRow("README.md", "```text\nDPM\n```\n\nDPM starts.", 5)]
        [DataRow("Sample.cs", "// Starts DPM first", 1)]
        [DataRow("Sample.cs", "_logger.Info(\"Registered DPM shell extension\");", 1)]
        [DataRow("Sample.cs", "Path.Combine(root, \"DPM-Tests\", \"A.DPM\", DPM_EVENT_TRACE)", 0)]
        [DataRow("Sample.cs", "// Made by DPM Shortcut Builder", 0)]
        public void Check_ReportsTheLineOfAShortAppName(string file, string source, int line) => Assert.AreEqual(line, AppName.Check(file, source).SingleOrDefault()?.Line ?? 0);

        [TestMethod]
        [TestCategory("Style")]
        [DataRow("class C\n{\n    // Why\n    void M() { Call(); }\n}\n")]
        [DataRow("class C\n{\n    // Why\n    void M() { Call();\n    }\n}\n")]
        public void Fix_CodeOnBraceLine_IsNeverMovedIntoComment(string source)
        {
            string result = CSharpStyle.Fix("Sample.cs", source);

            foreach (string line in result.Split('\n').Where(l => l.Contains("Call();", StringComparison.Ordinal)))
            {
                Assert.IsFalse(line.TrimStart().StartsWith("//", StringComparison.Ordinal), result);
            }
        }

        [TestMethod]
        [TestCategory("Style")]
        [DataRow("Sample.cpp", "auto s = R\"(// colour)\"; // colour\n", "auto s = R\"(// colour)\"; // color\n")]
        [DataRow("Sample.cpp", "auto s = LR\"(\"// colour)\"; // colour\n", "auto s = LR\"(\"// colour)\"; // color\n")]
        [DataRow("Sample.txt", "# colour\ncolour==1.0\n", "# color\ncolour==1.0\n")]
        public void FixSpelling_DataAndRawStrings_AreKept(string file, string source, string expected) => Assert.AreEqual(expected, Spelling.Fix(file, source));

        [TestMethod]
        [TestCategory("Style")]
        public void Check_ReportsBritishNamesForRenaming()
        {
            StyleFinding[] findings = [.. Spelling.Check("Sample.cs", "bool isCancelled = Normalise();")];
            CollectionAssert.AreEqual(new[] { "Cancelled", "Normalise" }, findings.Select(f => f.Message.Split('\'')[1]).ToArray());
            Assert.IsTrue(findings.All(f => f.Message.StartsWith("rename ", StringComparison.Ordinal)));
        }

        [TestMethod]
        [TestCategory("Style")]
        [DataRow("| A | Long header |\n|---|:---:|\n| wide cell | x |\n", "| A         | Long header |\n| --------- | :---------: |\n| wide cell | x           |\n")]
        [DataRow("| A   |\n| --- |\n| b   |\n", "| A   |\n| --- |\n| b   |\n")]
        [DataRow("```\n| A |\n|---|\n```\n", "```\n| A |\n|---|\n```\n")]
        [DataRow("| A | B |\n|---|---|\n| only one |\n", "| A | B |\n|---|---|\n| only one |\n")]
        [DataRow("| A | B |\n|---|---|\n| `a\\|b` | 🖥️ |\n", "| A      | B   |\n| ------ | --- |\n| `a\\|b` | 🖥️  |\n")]
        [DataRow("| A | B |\n|---|---|\n| ✅ | ⚠️ |\n", "| A   | B   |\n| --- | --- |\n| ✅  | ⚠️  |\n")]
        [DataRow("````\n```\n| A |\n|---|\n````\n", "````\n```\n| A |\n|---|\n````\n")]
        public void Fix_AlignsMarkdownTables(string source, string expected) => Assert.AreEqual(expected, MarkdownStyle.Fix(source));

        [TestMethod]
        [TestCategory("Style")]
        [DataRow("* **B** — b.\n", "- **B** — b.\n")]
        [DataRow("- **B** — b.\n\n+ **C** — c.\n", "- **B** — b.\n- **C** — c.\n")]
        [DataRow("- **B** — b.\n***\n## [1.0.0] - 2026-01-01\n", "- **B** — b.\n\n---\n\n<a id=\"1.0.0\"></a>\n## [1.0.0] - 2026-01-01\n")]
        [DataRow("- **B** — b.\n## [1.0.0] - 2026-01-01\n", "- **B** — b.\n\n---\n\n<a id=\"1.0.0\"></a>\n## [1.0.0] - 2026-01-01\n")]
        [DataRow("---\n<a id=\"1.0\"></a>\n\n## [1.0.0] - 2026-01-01\n", "---\n\n<a id=\"1.0.0\"></a>\n## [1.0.0] - 2026-01-01\n")]
        [DataRow("### fix — a\n- **B** — b.  \n\n\n### fix — c", "### fix — a\n\n- **B** — b.\n\n### fix — c\n")]
        [DataRow("### fix — a\r\n* **B** — b.\r\n", "### fix — a\r\n\r\n- **B** — b.\r\n")]
        [DataRow("One.\nTwo.\n\nThree.\n", "One.\nTwo.\n\nThree.\n")]
        [DataRow("```yaml\n* a\n# b  \n***\n\n\n- c\n```\n* **B** — b.\n", "```yaml\n* a\n# b  \n***\n\n\n- c\n```\n\n- **B** — b.\n")]
        [DataRow("- **B** — b\n  more.\n\n- **C** — c\nmore.\n", "- **B** — b\n  more.\n- **C** — c\nmore.\n")]
        [DataRow("One.\n<a id=\"x\"></a>\nTwo.\n", "One.\n<a id=\"x\"></a>\nTwo.\n")]
        [DataRow("<a id=\"1.0.1\"></a>\n## [1.0.1] - 2026-01-01\n\n_[o/r](https://github.com/o/r/releases/tag/1.0.0)_\n\n- **Managed suite — 5 → 7 tests** — a.\n\n---\n\n<a id=\"1.0.0\"></a>\n## [1.0.0] - 2026-01-01\n\n_[o/r](https://github.com/o/r/releases/tag/1.0.0)_\n\n- **Managed suite — 3 → 5 tests** — a.\n", "<a id=\"1.0.1\"></a>\n## [1.0.1] - 2026-01-01\n\n_[o/r](https://github.com/o/r/releases/tag/1.0.1)_\n\n- **Managed suite — 5 → 7 tests** — a.\n\n---\n\n<a id=\"1.0.0\"></a>\n## [1.0.0] - 2026-01-01\n\n_[o/r](https://github.com/o/r/releases/tag/1.0.0)_\n\n- **Managed suite — 3 → 5 tests** — a.\n")]
        [DataRow("<a id=\"1.0.1\"></a>\n## [1.0.1] - 2026-01-01\n\n- **Managed suite — 5 → 7 tests** — a.\n\n---\n\n<a id=\"1.0.0\"></a>\n## [1.0.0] - 2026-01-01\n\n_[o/r](https://github.com/o/r/releases/tag/1.0.0)_\n\n- **Managed suite — 3 → 5 tests** — a.\n", "<a id=\"1.0.1\"></a>\n## [1.0.1] - 2026-01-01\n\n_[o/r](https://github.com/o/r/releases/tag/1.0.1)_\n\n- **Managed suite — 5 → 7 tests** — a.\n\n---\n\n<a id=\"1.0.0\"></a>\n## [1.0.0] - 2026-01-01\n\n_[o/r](https://github.com/o/r/releases/tag/1.0.0)_\n\n- **Managed suite — 3 → 5 tests** — a.\n")]
        [DataRow("<a id=\"1.0.1\"></a>\n## [1.0.1] - 2026-01-01\n\n_[o/r](https://github.com/o/r/releases/tag/1.0.1)_\n\n- **Managed suite — 5 → 7 tests** — a.\n\n---\n\n<a id=\"1.0.0\"></a>\n## [1.0.0] - 2026-01-01\n\n- **Managed suite — 3 → 5 tests** — a.\n", "<a id=\"1.0.1\"></a>\n## [1.0.1] - 2026-01-01\n\n_[o/r](https://github.com/o/r/releases/tag/1.0.1)_\n\n- **Managed suite — 5 → 7 tests** — a.\n\n---\n\n<a id=\"1.0.0\"></a>\n## [1.0.0] - 2026-01-01\n\n_[o/r](https://github.com/o/r/releases/tag/1.0.0)_\n\n- **Managed suite — 3 → 5 tests** — a.\n")]
        [DataRow("<a id=\"1.0.1\"></a>\n## [1.0.1] - 2026-01-01\n\n_[o/r](https://github.com/o/r/releases/tag/1.0.1)_\n\n- **Managed suite — 4 → 7 tests** — a.\n\n---\n\n<a id=\"1.0.0\"></a>\n## [1.0.0] - 2026-01-01\n\n_[o/r](https://github.com/o/r/releases/tag/1.0.0)_\n\n- **Managed suite — 3 → 5 tests** — a.\n", "<a id=\"1.0.1\"></a>\n## [1.0.1] - 2026-01-01\n\n_[o/r](https://github.com/o/r/releases/tag/1.0.1)_\n\n- **Managed suite — 5 → 7 tests** — a.\n\n---\n\n<a id=\"1.0.0\"></a>\n## [1.0.0] - 2026-01-01\n\n_[o/r](https://github.com/o/r/releases/tag/1.0.0)_\n\n- **Managed suite — 3 → 5 tests** — a.\n")]
        [DataRow("<a id=\"2.0.0\"></a>\n## [2.0.0] - 2026-01-01\n\n_[n/n](https://github.com/n/n/releases/tag/2.0.0)_\n\n### fix — a\n\n- **B** — b.\n\n### fix — c\n\n- **B** — b.\n\n### fix — d\n\n- **B** — b.\n\n---\n\n<a id=\"1.0.1\"></a>\n## [1.0.1] - 2026-01-01\n\n### fix — a\n\n- **B** — b.\n\n---\n\n<a id=\"1.0.0\"></a>\n## [1.0.0] - 2026-01-01\n\n_[o/o](https://github.com/o/o/releases/tag/1.0.0)_\n", "<a id=\"2.0.0\"></a>\n## [2.0.0] - 2026-01-01\n\n_[n/n](https://github.com/n/n/releases/tag/2.0.0)_\n\n### fix — a\n\n- **B** — b.\n\n### fix — c\n\n- **B** — b.\n\n### fix — d\n\n- **B** — b.\n\n---\n\n<a id=\"1.0.1\"></a>\n## [1.0.1] - 2026-01-01\n\n_[o/o](https://github.com/o/o/releases/tag/1.0.1)_\n\n### fix — a\n\n- **B** — b.\n\n---\n\n<a id=\"1.0.0\"></a>\n## [1.0.0] - 2026-01-01\n\n_[o/o](https://github.com/o/o/releases/tag/1.0.0)_\n")]
        [DataRow("<a id=\"1.0.1\"></a>\n## [1.0.1] - 2026-01-01\n\n_[o/r](https://github.com/o/r/releases/tag/1.0.1)_\n\n---\n\n<a id=\"1.0.0\"></a>\n## [1.0.0] - 2026-01-01\n\n[o/r](https://github.com/o/r/releases/tag/1.0.0)\n\n### fix — a\n\n- **B** — b.\n", "<a id=\"1.0.1\"></a>\n## [1.0.1] - 2026-01-01\n\n_[o/r](https://github.com/o/r/releases/tag/1.0.1)_\n\n---\n\n<a id=\"1.0.0\"></a>\n## [1.0.0] - 2026-01-01\n\n[o/r](https://github.com/o/r/releases/tag/1.0.0)\n\n### fix — a\n\n- **B** — b.\n")]
        [DataRow("<a id=\"1.0.1\"></a>\n## [1.0.2] - 2026-01-01\n\n_[o/r](https://github.com/o/r/releases/tag/1.0.1)_\n", "<a id=\"1.0.1\"></a>\n## [1.0.2] - 2026-01-01\n\n_[o/r](https://github.com/o/r/releases/tag/1.0.1)_\n")]
        public void Fix_LaysOutTheChangelog(string source, string expected)
        {
            string result = ChangelogStyle.Fix(source);
            Assert.AreEqual(expected, result);
            Assert.AreEqual(result, ChangelogStyle.Fix(result));
        }

        [TestMethod]
        [TestCategory("Style")]
        [DataRow("", "", "")]
        [DataRow("[1.0.1] - 2026-02-01", "[1.1] - 2026-02-01", "version:6")]
        [DataRow("[1.0.1] - 2026-02-01", "[1.0.1] - 2026-02-31", "version:6")]
        [DataRow("[1.0.1] - 2026-02-01", "[1.0.1] - 2025-02-01", "version:23")]
        [DataRow("[1.0.1] - 2026-02-01", "[0.9.0] - 2026-02-01", "version:6 version:23")]
        [DataRow("### fix — a", "### chore — a", "entry:12")]
        [DataRow("### fix — a", "### fix: a", "entry:12")]
        [DataRow("### fix — a", "### fix — a\n\n### fix — b", "entry:12")]
        [DataRow("### test — regression coverage", "### test — more", "entry:16")]
        [DataRow("**B** — b.", "**B** — b", "entry:14")]
        [DataRow("**B** — b.", "**B:** b.", "entry:14")]
        [DataRow("**B** — b.", "**B.** — b.", "entry:14")]
        [DataRow("**B** — b.", "**B** — b — c — d.", "entry:14")]
        [DataRow("**B** — b.", "**B** — reads \"b — c\".", "")]
        [DataRow("**B** — b.", "**B** — ~~b.", "entry:14")]
        [DataRow("**B** — b.", "**B** — b, see [1.0.0](#1.0.0).", "")]
        [DataRow("**B** — b.", "**B** — b, see [1.0.2](#1.0.2).", "link:14")]
        [DataRow("**B** — b.", "**B** — b, see [older](#1.0.0).", "link:14")]
        [DataRow("**B** — b.", "**B** — b, see [1.0.1](#1.0.1).", "link:14")]
        [DataRow("**B** — b.", "**B** — b.\n\n---\n\nText.", "version:16")]
        [DataRow("- Adapting", "### fix — c\n\n- Adapting", "entry:12")]
        [DataRow("**B** — b.", "**B** — b\n  and c.", "entry:15")]
        [DataRow("**B** — b.", "**B** — b.\n  - Detail.", "entry:15")]
        [DataRow("**B** — b.", "**B** — b.\n\n```yaml\n# note\n- a\n```", "")]
        [DataRow("**B** — b.", "**Managed suite — 7 → 9 tests** — covers b.", "entry:14")]
        [DataRow(") by [a](https://github.com/a)", ")", "entry:10")]
        [DataRow("covers a — still published.", "covers a. *Replaced in [1.0.1](#1.0.1).*", "")]
        [DataRow("**B** — b.", "**B** — b. *Replaced in [1.0.0](#1.0.0).*", "link:14")]
        [DataRow("1.0.1\"></a>\n## [1.0.1] - 2026-02-01\n\n_[P](https://github.com/o/r/releases/tag/1.0.1)_", "1.1.0\"></a>\n## [1.1.0] - 2025-02-01\n\n_[P](https://github.com/o/r/releases/tag/1.1.0)_", "")]
        [DataRow("[1.0.0] - 2026-01-01", "[1.0.1] - 2026-03-01", "version:23 version:23")]
        [DataRow("## [1.0.1]", "## [1.0.2]", "version:6")]
        [DataRow("_[P](https://github.com/o/r/releases/tag/1.0.0)_", "[P](https://github.com/o/r/releases/tag/1.0.0)", "version:23")]
        public void Check_ReportsChangelogStructure(string before, string after, string expected)
        {
            const string valid = """
                                 # Changelog

                                 ---

                                 <a id="1.0.1"></a>
                                 ## [1.0.1] - 2026-02-01

                                 _[P](https://github.com/o/r/releases/tag/1.0.1)_

                                 - Adapting [fixes](https://github.com/o/r) by [a](https://github.com/a) — c.

                                 ### fix — a

                                 - **B** — b.

                                 ### test — regression coverage

                                 - **Managed suite — 5 → 7 tests** — covers b.

                                 ---

                                 <a id="1.0.0"></a>
                                 ## [1.0.0] - 2026-01-01

                                 _[P](https://github.com/o/r/releases/tag/1.0.0)_

                                 ### test — older name

                                 - **Managed suite — 3 → 5 tests** — covers a — still published.

                                 """;
            string source = valid.ReplaceLineEndings("\n");
            string changed = before.Length == 0 ? source : source.Replace(before, after, StringComparison.Ordinal);
            StyleFinding[] findings = [.. ChangelogStyle.Check("CHANGELOG.md", changed).Where(f => f.Rule != "changelog-layout")];
            Assert.AreEqual(
                expected,
                string.Join(' ', findings.Select(f => $"{f.Rule["changelog-".Length..]}:{f.Line}")),
                string.Join('\n', findings.Select(f => f.Message)));
        }

        [TestMethod]
        [TestCategory("Style")]
        public void AddItem_PlacesFilesInTheFolderForTheirDirectory()
        {
            const string folder = "2150E333-8FDC-42A3-9474-1A3956D46DE8";
            string solution = $"Project(\"{{{folder}}}\") = \"docs\", \"docs\", \"{{00000000-0000-4000-8000-000000000001}}\"\n\tProjectSection(SolutionItems) = preProject\n\t\tdocs\\b.md = docs\\b.md\n\tEndProjectSection\nEndProject\nGlobal\n\tGlobalSection(NestedProjects) = preSolution\n\tEndGlobalSection\nEndGlobal";

            string sorted = SolutionStyle.AddItem(solution, "docs/a.md");
            string nested = SolutionStyle.AddItem(solution, "docs/guide/c.md");

            StringAssert.Contains(sorted, "\t\tdocs\\a.md = docs\\a.md\n\t\tdocs\\b.md = docs\\b.md");
            StringAssert.Contains(nested, "\"guide\", \"guide\"");
            StringAssert.Contains(nested, "\t\tdocs\\guide\\c.md = docs\\guide\\c.md");
            StringAssert.Contains(nested, "} = {00000000-0000-4000-8000-000000000001}");
        }

        [TestMethod]
        [TestCategory("Style")]
        public void AddItem_CreatesNestingAndSortsItems()
        {
            const string folder = "2150E333-8FDC-42A3-9474-1A3956D46DE8";
            string solution = $"Project(\"{{{folder}}}\") = \"docs\", \"docs\", \"{{00000000-0000-4000-8000-000000000001}}\"\n\tProjectSection(SolutionItems) = preProject\n\t\tdocs\\c.md = docs\\c.md\n\t\tdocs\\b.md = docs\\b.md\n\tEndProjectSection\nEndProject\nGlobal\nEndGlobal";

            string nested = SolutionStyle.AddItem(solution, "docs/guide/a.md");

            StringAssert.Contains(nested, "\t\tdocs\\b.md = docs\\b.md\n\t\tdocs\\c.md = docs\\c.md");
            StringAssert.Contains(nested, "\tGlobalSection(NestedProjects) = preSolution\n\t\t{");
            Assert.HasCount(1, SolutionStyle.LayoutFindings(solution));
        }

        [TestMethod]
        [TestCategory("Style")]
        public void RemoveItem_DropsEmptySectionsAndFolders()
        {
            const string folder = "2150E333-8FDC-42A3-9474-1A3956D46DE8";
            string solution = $"Project(\"{{{folder}}}\") = \"docs\", \"docs\", \"{{00000000-0000-4000-8000-000000000001}}\"\nEndProject\nProject(\"{{{folder}}}\") = \"guide\", \"guide\", \"{{00000000-0000-4000-8000-000000000002}}\"\n\tProjectSection(SolutionItems) = preProject\n\t\tdocs\\guide\\a.md = docs\\guide\\a.md\n\tEndProjectSection\nEndProject\nGlobal\n\tGlobalSection(NestedProjects) = preSolution\n\t\t{{00000000-0000-4000-8000-000000000002}} = {{00000000-0000-4000-8000-000000000001}}\n\tEndGlobalSection\nEndGlobal";

            string removed = SolutionStyle.RemoveItem(solution, "docs/guide/a.md");

            Assert.AreEqual("Global\n\tGlobalSection(NestedProjects) = preSolution\n\tEndGlobalSection\nEndGlobal", removed);
            Assert.IsFalse(SolutionStyle.NeedsTidy(removed));
            Assert.IsTrue(SolutionStyle.NeedsTidy(solution.Replace("\t\tdocs\\guide\\a.md = docs\\guide\\a.md\n", string.Empty)));
        }

        [TestMethod]
        [TestCategory("Style")]
        [DataRow("class T\n{\n    // Native layout: the name sits at offset 24\n    const int Offset = 24;\n}\n", 1)]
        [DataRow("class T\n{\n    // Offsets\n    const int A = 1;\n    const int B = 2;\n}\n", 0)]
        [DataRow("class T\n{\n    const int Offset = 24;\n}\n", 0)]
        public void Advise_ListsCommentsAboveDeclarations(string source, int expected) => Assert.HasCount(expected, CSharpStyle.Advise("Sample.cs", source).Where(f => f.Rule == "comment-top"));

        [TestMethod]
        [TestCategory("Style")]
        [DataRow("probe")]
        [DataRow("unknown")]
        public void Run_RejectsIncompleteCommands(string command)
        {
            using StringWriter error = new();

            Assert.AreEqual(2, StyleCommands.Run([command], AppContext.BaseDirectory, error));
            StringAssert.StartsWith(error.ToString(), "Usage:");
        }

        [TestMethod]
        [TestCategory("Style")]
        [DataRow("class T\n{\n    private static readonly int[] Sizes = [];\n    private const int limit = 1;\n    public int size { get; }\n}\n", 3)]
        [DataRow("class T\n{\n    private static readonly DependencyProperty SizeProperty = null;\n    private readonly int _size;\n    public static readonly int Limit = 1;\n}\n", 0)]
        [DataRow("struct T\n{\n    int cbSize;\n}\n", 0)]
        [DataRow("class T\n{\n    void run(int Size) { int Total = Size; }\n}\n", 3)]
        [DataRow("record T(int Size);\n", 0)]
        public void Check_ReportsNames(string source, int expected) => Assert.HasCount(expected, Findings("Sample.cs", source, "name").ToArray());

        [TestMethod]
        [TestCategory("Style")]
        [DataRow("class T\n{\n    int[] _a = [" +
                 LongNumbers +
                 "];\n    string _b = \"" +
                 LongNumbers +
                 "\";\n    int[] _c = Sort([" +
                 LongNumbers +
                 "], 1);\n    const string " +
                 LongName +
                 " = \"x\";\n}\n", "width", 2)]
        [DataRow("class T\n{\n    void M()\n    {\n        if (A) { B(); C(); }\n        while (A) { B(); }\n        Run(() => { B(); C(); });\n    }\n}\n", "packed-block", 1)]
        [DataRow("class T\n{\n    #region Empty\n\n    #endregion\n\n    #region Used\n\n    int _a;\n\n    #endregion\n}\n", "empty-region", 1)]
        public void Check_ReportsWideListsPackedBlocksAndEmptyRegions(string source, string rule, int expected)
        {
            Assert.HasCount(expected, Findings("Sample.cs", source, rule).ToArray());
            Assert.HasCount(expected, Findings("Sample.cs", source.Replace("\n", "\r\n", StringComparison.Ordinal), rule).ToArray());
        }

        private const string LongName = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";

        private const string LongNumbers = "100000001, 100000002, 100000003, 100000004, 100000005, 100000006, 100000007, 100000008, 100000009, 100000010, 100000011, 100000012, 100000013, 100000014, 100000015";

        private static IEnumerable<StyleFinding> Findings(string file, string source, string rule) => CSharpStyle.Check(file, source).Where(f => rule == null || f.Rule == rule);
    }
}
