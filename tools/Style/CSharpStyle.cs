using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace DisplayProfileManager.SourceStyle
{
    internal static partial class CSharpStyle
    {
        private static readonly string[] _fixtureWords =
        [
            "Desk",
            "TV",
            "Gaming",
            "Living Room",
            "Samsung",
            "Dell",
            "LG",
            "ASUS",
            "Asus",
            "Acer",
            "BenQ",
            "AOC",
            "Gigabyte",
            "Philips",
            "ViewSonic",
            "Alienware",
            "Odyssey",
            "Logitech",
            "Razer",
            "Corsair",
            "SteelSeries",
            "Realtek",
            "HyperX",
            "Focusrite",
            "Elgato",
            "SAM",
            "DEL",
            "GSM",
            "ACI",
            "AUS",
            "ACR",
            "BNQ",
            "GBT",
            "PHL",
            "VSC"
        ];

        private const int WrapWidth = 160;
        private const int ArrowWrapWidth = 250;

        private delegate void Report(int position, string rule, string message, StyleEdit? edit = null);

        public static IEnumerable<StyleFinding> Check(string file, string text)
        {
            var findings = new List<StyleFinding>();
            Run(file, text, (position, rule, message, _) => findings.Add(new StyleFinding(file, StyleRunner.LineOf(text, position), rule, message)));
            return findings;
        }

        public static string Fix(string file, string text)
        {
            for (int pass = 0; pass < 20; pass++)
            {
                var edits = new List<StyleEdit>();
                Run(file, text, (_, _, _, edit) =>
                {
                    if (edit != null)
                        edits.Add(edit.Value);
                });
                string next = StyleRunner.Apply(text, edits);
                if (next == text)
                {
                    return text;
                }

                text = next;
            }

            throw new InvalidOperationException($"{file}: the fixes did not settle after 20 passes");
        }

        public static IEnumerable<StyleFinding> Advise(string file, string text)
        {
            SyntaxNode root = Parse(text);
            foreach (SyntaxNode node in root.DescendantNodes())
            {
                if (node is not (BaseFieldDeclarationSyntax or BasePropertyDeclarationSyntax { AccessorList: not null })) continue;

                SyntaxTrivia attached = AttachedComment(node);
                if (!attached.IsKind(SyntaxKind.None) && !LabelsGroup(node))
                {
                    yield return new StyleFinding(
                        file,
                        StyleRunner.LineOf(text, attached.SpanStart),
                        "comment-top",
                        "keep this comment only if it gives a reason the code cannot show; remove one that says what the declaration does");
                }
            }
        }

        private static void Run(string file, string text, Report report)
        {
            SyntaxNode root = Parse(text);
            bool test = file.StartsWith("DisplayProfileManager.Tests/", StringComparison.Ordinal);
            string newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
            CheckWrapping(root, text, report);
            CheckWidth(root, text, newline, report);
            CheckSiblings(root, text, newline, report);
            CheckListLines(root, text, newline, report);
            CheckEmptyBodies(root, text, newline, report);
            CheckLogicalOperators(root, text, newline, report);
            CheckBraces(root, text, newline, test, report);
            CheckBlankLines(root, newline, report);
            CheckBracePadding(root, text, report);
            CheckArrowMembers(root, report);
            CheckArrowBodies(root, text, report);
            CheckCommentPlacement(root, text, newline, test, report);
            CheckCommentText(root, text, report);
            CheckNames(root, report);
            CheckPackedBlocks(root, text, report);
            CheckEmptyRegions(root, text, report);
            if (!test)
                CheckMessagePeriods(root, report);
            if (test)
                CheckTests(root, text, newline, file != StyleRunner.RuleSamples, report);
        }

        private static SyntaxNode Parse(string text) => CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.Preview)).GetRoot();

        #region Wrapping

        private static void CheckWrapping(SyntaxNode root, string text, Report report)
        {
            foreach ((SyntaxToken first, SyntaxToken last) in Units(root))
            {
                if (first.IsKind(SyntaxKind.None) || last.IsKind(SyntaxKind.None) || last.Span.End <= first.SpanStart || SameLine(first, last)) continue;

                if (first.Parent.AncestorsAndSelf().Any(n => FollowsSplitSibling(n, text)) &&
                    last.Kind() is SyntaxKind.CloseParenToken or SyntaxKind.SemicolonToken &&
                    first.Parent.FirstAncestorOrSelf<BlockSyntax>() == null) continue;

                // Blocks, initializers, and comments keep their lines
                string joined = Join(root, text, first, last);
                if (joined == null) continue;

                int arrow = ArrowWidth(text, first, last, joined);
                int limit = arrow > 0 || IsArrowMember(first, last) ? ArrowWrapWidth : WrapWidth;
                if ((arrow > 0 ? arrow : JoinedWidth(text, first, last, joined)) <= limit)
                {
                    report(
                        first.SpanStart,
                        "wrap",
                        $"join this onto one line; it fits in {limit} columns",
                        new StyleEdit(first.SpanStart, last.Span.End - first.SpanStart, joined));
                }
            }
        }

        private static int JoinedWidth(string text, SyntaxToken first, SyntaxToken last, string joined)
        {
            int lineStart = text.LastIndexOf('\n', Math.Max(first.SpanStart - 1, 0)) + 1;
            int lineEnd = text.IndexOf('\n', last.Span.End);
            string after = text[last.Span.End..(lineEnd < 0 ? text.Length : lineEnd)].TrimEnd('\r', ' ');
            return first.SpanStart - lineStart + joined.Length + after.Length;
        }

        private static IEnumerable<(SyntaxToken First, SyntaxToken Last)> Units(SyntaxNode root)
        {
            foreach (SyntaxNode node in root.DescendantNodes())
            {
                switch (node)
                {
                    case BlockSyntax:
                        break;
                    case IfStatementSyntax s:
                        yield return (s.IfKeyword, s.CloseParenToken);
                        break;
                    case WhileStatementSyntax s:
                        yield return (s.WhileKeyword, s.CloseParenToken);
                        break;
                    case DoStatementSyntax s:
                        yield return (s.WhileKeyword, s.SemicolonToken);
                        break;
                    case ForStatementSyntax s:
                        yield return (s.ForKeyword, s.CloseParenToken);
                        break;
                    case CommonForEachStatementSyntax s:
                        yield return (s.GetFirstToken(), s.CloseParenToken);
                        break;
                    case UsingStatementSyntax s:
                        yield return (s.GetFirstToken(), s.CloseParenToken);
                        break;
                    case LockStatementSyntax s:
                        yield return (s.LockKeyword, s.CloseParenToken);
                        break;
                    case FixedStatementSyntax s:
                        yield return (s.FixedKeyword, s.CloseParenToken);
                        break;
                    case SwitchStatementSyntax s:
                        yield return (s.SwitchKeyword, s.OpenBraceToken.GetPreviousToken());
                        break;
                    case CatchClauseSyntax s:
                        yield return (s.CatchKeyword, s.Block.OpenBraceToken.GetPreviousToken());
                        break;
                    case LocalFunctionStatementSyntax s:
                        yield return Header(s, s.AttributeLists, s.Body);
                        break;
                    case CheckedStatementSyntax or UnsafeStatementSyntax or LabeledStatementSyntax or TryStatementSyntax:
                        break;
                    case StatementSyntax s:
                        yield return (s.GetFirstToken(), s.GetLastToken());
                        break;
                    case BaseMethodDeclarationSyntax m:
                        yield return Header(m, m.AttributeLists, m.Body);
                        break;
                    case BasePropertyDeclarationSyntax p:
                        yield return p.AccessorList == null || SameLine(p.AccessorList.OpenBraceToken, p.AccessorList.CloseBraceToken)
                            ? (AfterAttributes(p, p.AttributeLists), p.GetLastToken())
                            : (AfterAttributes(p, p.AttributeLists), p.AccessorList.OpenBraceToken.GetPreviousToken());
                        break;
                    case AccessorDeclarationSyntax a when a.Body == null:
                        yield return (AfterAttributes(a, a.AttributeLists), a.GetLastToken());
                        break;
                    case BaseFieldDeclarationSyntax f:
                        yield return (AfterAttributes(f, f.AttributeLists), f.GetLastToken());
                        break;
                    case BaseTypeDeclarationSyntax t:
                        yield return t.OpenBraceToken.IsKind(SyntaxKind.None) || t.OpenBraceToken.IsMissing
                            ? (AfterAttributes(t, t.AttributeLists), t.GetLastToken())
                            : (AfterAttributes(t, t.AttributeLists), t.OpenBraceToken.GetPreviousToken());
                        break;
                    case DelegateDeclarationSyntax d:
                        yield return (AfterAttributes(d, d.AttributeLists), d.GetLastToken());
                        break;
                    case AttributeListSyntax a:
                        yield return (a.GetFirstToken(), a.GetLastToken());
                        break;
                    case SwitchExpressionArmSyntax a:
                        yield return (a.GetFirstToken(), a.GetLastToken());
                        break;
                    case SwitchLabelSyntax l:
                        yield return (l.GetFirstToken(), l.GetLastToken());
                        break;
                    case ExpressionSyntax e when e.Parent is InitializerExpressionSyntax:
                        yield return (e.GetFirstToken(), e.GetLastToken());
                        break;
                    case CollectionElementSyntax e:
                        yield return (e.GetFirstToken(), e.GetLastToken());
                        break;
                    case ArgumentSyntax a when a.Parent is BaseArgumentListSyntax list && !SameLine(list.GetFirstToken(), list.GetLastToken()):
                        yield return (a.GetFirstToken(), a.GetLastToken());
                        break;
                }
            }
        }

        private static (SyntaxToken, SyntaxToken) Header(SyntaxNode member, SyntaxList<AttributeListSyntax> attributes, BlockSyntax body)
        {
            return body == null
                ? (AfterAttributes(member, attributes), member.GetLastToken())
                : (AfterAttributes(member, attributes), body.OpenBraceToken.GetPreviousToken());
        }

        private static SyntaxToken AfterAttributes(SyntaxNode node, SyntaxList<AttributeListSyntax> attributes) => attributes.Count == 0 ? node.GetFirstToken() : attributes[^1].GetLastToken().GetNextToken();

        private static string Join(SyntaxNode root, string text, SyntaxToken first, SyntaxToken last)
        {
            var span = Microsoft.CodeAnalysis.Text.TextSpan.FromBounds(first.SpanStart, last.Span.End);
            foreach (SyntaxNode inner in root.DescendantNodes(span))
            {
                if (span.Contains(inner.Span) && KeepsLines(inner) && !SameLine(inner.GetFirstToken(), inner.GetLastToken()))
                {
                    return null;
                }
            }

            var joined = new StringBuilder();
            SyntaxToken token = first;
            while (true)
            {
                if (token.Text.Contains('\n'))
                {
                    return null;
                }

                joined.Append(token.Text);
                if (token == last) break;

                SyntaxToken next = token.GetNextToken(
                    includeZeroWidth: false,
                    includeSkipped: true,
                    includeDirectives: true,
                    includeDocumentationComments: false);
                if (next.IsKind(SyntaxKind.None) || next.SpanStart > last.SpanStart)
                {
                    return null;
                }

                if (token.TrailingTrivia.Concat(next.LeadingTrivia).Any(t => !t.IsKind(SyntaxKind.WhitespaceTrivia) && !t.IsKind(SyntaxKind.EndOfLineTrivia)))
                {
                    return null;
                }

                string between = text[token.Span.End..next.SpanStart];
                joined.Append(between.Contains('\n') ? Separator(token, next) : between);
                token = next;
            }

            return joined.ToString();
        }

        private static void CheckLogicalOperators(SyntaxNode root, string text, string newline, Report report)
        {
            foreach (BinaryExpressionSyntax chain in root.DescendantNodes().OfType<BinaryExpressionSyntax>())
            {
                if (!IsLogical(chain) || IsLogical(chain.Parent) || SameLine(chain, chain)) continue;

                int column = Column(text, chain.SpanStart);
                foreach (BinaryExpressionSyntax part in chain.DescendantNodesAndSelf(IsLogical).OfType<BinaryExpressionSyntax>().Where(IsLogical))
                {
                    SyntaxToken before = part.OperatorToken.GetPreviousToken();
                    SyntaxToken after = part.Right.GetFirstToken();
                    bool leads = !SameLine(before, part.OperatorToken);
                    if (!leads && (SameLine(part.OperatorToken, after) || Column(text, after.SpanStart) == column)) continue;

                    bool commented = before.TrailingTrivia
                        .Concat(part.OperatorToken.LeadingTrivia)
                        .Concat(part.OperatorToken.TrailingTrivia)
                        .Concat(after.LeadingTrivia)
                        .Any(IsCommentOrDirective);
                    StyleEdit? edit = commented
                        ? null
                        : new StyleEdit(before.Span.End, after.SpanStart - before.Span.End, $" {part.OperatorToken.Text}{newline}{new string(' ', column)}");
                    report(
                        part.OperatorToken.SpanStart,
                        "operator-wrap",
                        $"end the line with {part.OperatorToken.Text} and align the next operand under the first one",
                        edit);
                }
            }
        }

        private static bool IsLogical(SyntaxNode node) => node.IsKind(SyntaxKind.LogicalAndExpression) || node.IsKind(SyntaxKind.LogicalOrExpression);

        private static int Column(string text, int position) => position - text.LastIndexOf('\n', Math.Max(position - 1, 0)) - 1;

        private static bool KeepsLines(SyntaxNode node)
        {
            return node is BlockSyntax or
                           InitializerExpressionSyntax or
                           AnonymousObjectCreationExpressionSyntax or
                           CollectionExpressionSyntax or
                           SwitchExpressionSyntax or
                           PropertyPatternClauseSyntax or
                           ListPatternSyntax or
                           QueryExpressionSyntax or
                           AccessorListSyntax;
        }

        private static string Separator(SyntaxToken previous, SyntaxToken next)
        {
            if (next.Kind() is SyntaxKind.CloseParenToken or
                               SyntaxKind.CloseBracketToken or
                               SyntaxKind.CommaToken or
                               SyntaxKind.SemicolonToken or
                               SyntaxKind.DotToken)
            {
                return string.Empty;
            }

            if (next.IsKind(SyntaxKind.QuestionToken) && next.Parent is ConditionalAccessExpressionSyntax)
            {
                return string.Empty;
            }

            if (next.IsKind(SyntaxKind.ExclamationToken) && next.Parent is PostfixUnaryExpressionSyntax)
            {
                return string.Empty;
            }

            if (previous.Kind() is SyntaxKind.OpenParenToken or SyntaxKind.OpenBracketToken or SyntaxKind.DotToken)
            {
                return string.Empty;
            }

            return previous.IsKind(SyntaxKind.QuestionToken) && previous.Parent is ConditionalAccessExpressionSyntax ? string.Empty : " ";
        }

        #endregion

        #region Braces

        private static void CheckBraces(SyntaxNode root, string text, string newline, bool test, Report report)
        {
            foreach (SyntaxNode node in root.DescendantNodes())
            {
                (SyntaxToken header, StatementSyntax body) = node switch
                {
                    IfStatementSyntax s => (s.CloseParenToken, s.Statement),
                    ElseClauseSyntax s => (s.ElseKeyword, s.Statement),
                    WhileStatementSyntax s => (s.CloseParenToken, s.Statement),
                    ForStatementSyntax s => (s.CloseParenToken, s.Statement),
                    CommonForEachStatementSyntax s => (s.CloseParenToken, s.Statement),
                    UsingStatementSyntax s => (s.CloseParenToken, s.Statement),
                    LockStatementSyntax s => (s.CloseParenToken, s.Statement),
                    FixedStatementSyntax s => (s.CloseParenToken, s.Statement),
                    _ => (default, null),
                };
                if (body == null ||
                    body is BlockSyntax or IfStatementSyntax ||
                    (node is UsingStatementSyntax or FixedStatementSyntax && body is UsingStatementSyntax or FixedStatementSyntax)) continue;

                string reason = BraceReason(node, body, test);
                if (reason != null)
                {
                    report(body.SpanStart, "braces", reason, Brace(text, newline, header, body));
                    continue;
                }

                if (node is IfStatementSyntax { Else: null } &&
                    IsEscape(body) &&
                    !SameLine(header, body.GetFirstToken()) &&
                    SameLine(((IfStatementSyntax)node).IfKeyword, header) &&
                    SameLine(body.GetFirstToken(), body.GetLastToken()) &&
                    !body.GetLeadingTrivia().Any(IsCommentOrDirective) &&
                    !header.TrailingTrivia.Any(IsCommentOrDirective) &&
                    LineWidth(text, header) + 1 + body.Span.Length <= WrapWidth)
                {
                    report(
                        body.SpanStart,
                        "escape-line",
                        "keep a bare return, break, continue or throw on the line of its condition",
                        new StyleEdit(header.Span.End, body.SpanStart - header.Span.End, " "));
                }
            }
        }

        private static string BraceReason(SyntaxNode node, StatementSyntax body, bool test)
        {
            if (node is IfStatementSyntax or ElseClauseSyntax &&
                body is ReturnStatementSyntax { Expression: not null } or YieldStatementSyntax { RawKind: (int)SyntaxKind.YieldReturnStatement })
            {
                return "a branch that returns a value uses braces";
            }

            if (test &&
                body is ExpressionStatementSyntax { Expression: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax call } } &&
                call.Expression.ToString() is "Assert" or "CollectionAssert" or "StringAssert")
            {
                return "a test body that asserts uses braces";
            }

            return !SameLine(body.GetFirstToken(), body.GetLastToken()) ? "a body that spans lines uses braces" : null;
        }

        private static bool IsEscape(StatementSyntax body)
        {
            return body is ReturnStatementSyntax { Expression: null } or
                           BreakStatementSyntax or
                           ContinueStatementSyntax or
                           ThrowStatementSyntax or
                           YieldStatementSyntax { RawKind: (int)SyntaxKind.YieldBreakStatement };
        }

        private static StyleEdit? Brace(string text, string newline, SyntaxToken header, StatementSyntax body)
        {
            if (header.TrailingTrivia.Any(IsCommentOrDirective) ||
                body.GetLeadingTrivia().Any(IsCommentOrDirective) ||
                body.GetTrailingTrivia().Any(IsCommentOrDirective))
            {
                return null;
            }

            string indent = Indent(text, header.SpanStart);
            string bodyText = body.ToString();
            if (!SameLine(header, body.GetFirstToken()) && Indent(text, body.SpanStart) != indent + "    ")
            {
                return null;
            }

            string replacement = $"{newline}{indent}{{{newline}{indent}    {bodyText}{newline}{indent}}}";
            return new StyleEdit(header.Span.End, body.Span.End - header.Span.End, replacement);
        }

        #endregion

        #region Blank lines

        private static void CheckBlankLines(SyntaxNode root, string newline, Report report)
        {
            int leading = root
                .GetLeadingTrivia()
                .TakeWhile(t => t.IsKind(SyntaxKind.WhitespaceTrivia) || t.IsKind(SyntaxKind.EndOfLineTrivia))
                .Sum(t => t.FullSpan.Length);
            if (leading > 0)
                report(0, "blank-lines", "start the file without a blank line", new StyleEdit(0, leading, string.Empty));

            foreach (SyntaxNode container in root.DescendantNodesAndSelf())
            {
                SyntaxList<UsingDirectiveSyntax> usings = container switch
                {
                    CompilationUnitSyntax unit => unit.Usings,
                    BaseNamespaceDeclarationSyntax ns => ns.Usings,
                    _ => default,
                };
                SyntaxList<MemberDeclarationSyntax> members = container switch
                {
                    CompilationUnitSyntax unit => unit.Members,
                    BaseNamespaceDeclarationSyntax ns => ns.Members,
                    TypeDeclarationSyntax type => type.Members,
                    _ => default,
                };

                if (usings.Count > 0 &&
                    members.Count > 0 &&
                    container is not CompilationUnitSyntax { AttributeLists.Count: > 0 } &&
                    !HasDirective(members[0]) &&
                    BlankLinesBefore(members[0]) != 1)
                {
                    report(
                        members[0].SpanStart,
                        "blank-lines",
                        "leave exactly one blank line between the using directives and this declaration",
                        SetBlankLines(members[0], 1, newline));
                }

                for (int i = 1; i < members.Count; i++)
                {
                    MemberDeclarationSyntax previous = members[i - 1];
                    MemberDeclarationSyntax current = members[i];
                    if (HasDirective(current) || BlankLinesBefore(current) > 0) continue;

                    if (IsMultiLine(current))
                        report(current.SpanStart, "blank-lines", "add a blank line before this multi-line member", SetBlankLines(current, 1, newline));
                    else if (IsMultiLine(previous))
                    {
                        report(
                            current.SpanStart,
                            "blank-lines",
                            $"add a blank line after the multi-line member that ends on line {previous.GetLocation().GetLineSpan().EndLinePosition.Line + 1}",
                            SetBlankLines(current, 1, newline));
                    }
                }
            }
        }

        private static void CheckBracePadding(SyntaxNode root, string text, Report report)
        {
            foreach (SyntaxToken token in root.DescendantTokens())
            {
                if (token.IsKind(SyntaxKind.CloseBraceToken) && OwnLine(text, token.SpanStart))
                {
                    int lineStart = text.LastIndexOf('\n', Math.Max(token.SpanStart - 1, 0)) + 1;
                    int blankStart = lineStart;
                    while (blankStart > 0)
                    {
                        int previous = text.LastIndexOf('\n', Math.Max(blankStart - 2, 0)) + 1;
                        if (text[previous..blankStart].Trim().Length > 0) break;

                        blankStart = previous;
                    }

                    if (blankStart < lineStart)
                    {
                        report(
                            token.SpanStart,
                            "blank-lines",
                            "remove the blank line before this closing brace",
                            new StyleEdit(blankStart, lineStart - blankStart, string.Empty));
                    }
                }
                else if (token.IsKind(SyntaxKind.OpenBraceToken))
                {
                    int next = text.IndexOf('\n', token.Span.End) + 1;
                    if (next == 0 || text[token.Span.End..next].Trim().Length > 0) continue;

                    int end = text.IndexOf('\n', next) + 1;
                    if (end > 0 && text[next..end].Trim().Length == 0)
                        report(token.SpanStart, "blank-lines", "remove the blank line after this opening brace", new StyleEdit(next, end - next, string.Empty));
                }
            }
        }

        private static StyleEdit SetBlankLines(SyntaxNode node, int count, string newline)
        {
            SyntaxTriviaList leading = node.GetLeadingTrivia();
            int blankEnd = node.FullSpan.Start;
            foreach (SyntaxTrivia trivia in leading)
            {
                if (trivia.IsKind(SyntaxKind.EndOfLineTrivia))
                    blankEnd = trivia.Span.End;
                else if (!trivia.IsKind(SyntaxKind.WhitespaceTrivia)) break;
            }

            string blanks = string.Concat(Enumerable.Repeat(newline, count));
            return new StyleEdit(node.FullSpan.Start, blankEnd - node.FullSpan.Start, blanks);
        }

        private static bool IsMultiLine(SyntaxNode node)
        {
            SyntaxToken first = node.DescendantTokens().FirstOrDefault(t => !t.Parent.AncestorsAndSelf().OfType<AttributeListSyntax>().Any());
            return !SameLine(first, node.GetLastToken());
        }

        private static bool HasDirective(SyntaxNode node) => node.GetLeadingTrivia().Any(t => t.IsDirective);

        private static int BlankLinesBefore(SyntaxNode node) => node.GetLeadingTrivia().TakeWhile(t => t.IsKind(SyntaxKind.WhitespaceTrivia) || t.IsKind(SyntaxKind.EndOfLineTrivia)).Count(t => t.IsKind(SyntaxKind.EndOfLineTrivia));

        #endregion

        #region Expression bodies

        private static void CheckArrowBodies(SyntaxNode root, string text, Report report)
        {
            foreach (BlockSyntax body in root.DescendantNodes().OfType<BlockSyntax>())
            {
                (_, SyntaxToken headerEnd, SyntaxToken bodyEnd) = ArrowTarget(body);
                if (!CanUseArrow(body) || !SameLine(body.Statements[0].GetFirstToken(), body.Statements[0].GetLastToken())) continue;

                string expression = ArrowExpression(body.Statements[0]);
                if (expression != null && LineWidth(text, headerEnd) + $" => {expression};".Length <= ArrowWrapWidth)
                {
                    report(
                        body.SpanStart,
                        "arrow-body",
                        "a body with one short statement uses =>",
                        new StyleEdit(headerEnd.Span.End, bodyEnd.Span.End - headerEnd.Span.End, $" => {expression};"));
                }
            }
        }

        private static bool CanUseArrow(BlockSyntax body)
        {
            (SyntaxNode member, SyntaxToken headerEnd, SyntaxToken bodyEnd) = ArrowTarget(body);
            if (member == null || body.Statements.Count != 1 || ArrowExpression(body.Statements[0]) == null || !SameLine(AfterAttributes(member), headerEnd))
            {
                return false;
            }

            // The rewrite would drop a comment or directive in this span
            return !member.DescendantTrivia(TextSpan.FromBounds(headerEnd.Span.End, bodyEnd.Span.End), descendIntoTrivia: true).Any(IsCommentOrDirective) &&
                   !headerEnd.TrailingTrivia.Any(IsCommentOrDirective);
        }

        private static bool IsArrowMember(SyntaxToken first, SyntaxToken last)
        {
            SyntaxNode member = first.Parent?.AncestorsAndSelf().FirstOrDefault(n => n.GetLastToken() == last && ArrowBody(n) != null);
            return member != null && AfterAttributes(member) == first;
        }

        private static ArrowExpressionClauseSyntax ArrowBody(SyntaxNode node)
        {
            return node switch
            {
                BaseMethodDeclarationSyntax m => m.ExpressionBody,
                PropertyDeclarationSyntax p => p.ExpressionBody,
                IndexerDeclarationSyntax i => i.ExpressionBody,
                AccessorDeclarationSyntax a => a.ExpressionBody,
                LocalFunctionStatementSyntax l => l.ExpressionBody,
                _ => null,
            };
        }

        private static (SyntaxNode Member, SyntaxToken HeaderEnd, SyntaxToken BodyEnd) ArrowTarget(BlockSyntax body)
        {
            switch (body.Parent)
            {
                case MethodDeclarationSyntax or
                     ConstructorDeclarationSyntax or
                     OperatorDeclarationSyntax or
                     ConversionOperatorDeclarationSyntax or
                     LocalFunctionStatementSyntax:
                    return (body.Parent, body.OpenBraceToken.GetPreviousToken(), body.CloseBraceToken);
                case AccessorDeclarationSyntax { Parent: AccessorListSyntax list } accessor when IsPlainGetter(accessor, list):
                    return (list.Parent, list.OpenBraceToken.GetPreviousToken(), list.CloseBraceToken);
                case AccessorDeclarationSyntax accessor:
                    return (accessor, accessor.Keyword, body.CloseBraceToken);
                default:
                    return (null, default, default);
            }
        }

        private static bool IsCommentOrDirective(SyntaxTrivia trivia) => IsComment(trivia) || trivia.IsDirective || trivia.IsKind(SyntaxKind.DisabledTextTrivia);

        private static int LineWidth(string text, SyntaxToken token) => token.Span.End - (text.LastIndexOf('\n', Math.Max(0, token.SpanStart - 1)) + 1);

        private static string ArrowExpression(StatementSyntax statement)
        {
            return statement switch
            {
                ReturnStatementSyntax { Expression: not null } r => r.Expression.ToString(),
                ExpressionStatementSyntax e => e.Expression.ToString(),
                ThrowStatementSyntax { Expression: not null } t => "throw " + t.Expression,
                _ => null,
            };
        }

        private static int ArrowWidth(string text, SyntaxToken first, SyntaxToken last, string joined)
        {
            StatementSyntax statement = first.Parent?.AncestorsAndSelf().OfType<StatementSyntax>().FirstOrDefault(s => s.Parent is BlockSyntax);
            if (statement?.Parent is not BlockSyntax body || !CanUseArrow(body) || last.Span.End > statement.Span.End)
            {
                return 0;
            }

            string after = text[statement.SpanStart..first.SpanStart] + joined + text[last.Span.End..statement.Span.End];
            if (after.Contains('\n', StringComparison.Ordinal))
            {
                return 0;
            }

            joined = after.TrimEnd(';');

            (_, SyntaxToken headerEnd, _) = ArrowTarget(body);
            string expression = joined.StartsWith("return ", StringComparison.Ordinal) ? joined[7..] : joined;
            return LineWidth(text, headerEnd) + $" => {expression};".Length;
        }

        private static SyntaxToken AfterAttributes(SyntaxNode node)
        {
            return node switch
            {
                MemberDeclarationSyntax m => AfterAttributes(m, m.AttributeLists),
                LocalFunctionStatementSyntax l => AfterAttributes(l, l.AttributeLists),
                AccessorDeclarationSyntax a => AfterAttributes(a, a.AttributeLists),
                _ => node.GetFirstToken(),
            };
        }

        #endregion

        #region Members and comments

        private static void CheckArrowMembers(SyntaxNode root, Report report)
        {
            foreach (ArrowExpressionClauseSyntax arrow in root.DescendantNodes().OfType<ArrowExpressionClauseSyntax>())
            {
                if (arrow.Parent is MemberDeclarationSyntax or AccessorDeclarationSyntax or LocalFunctionStatementSyntax && IsMultiLine(arrow.Parent))
                    report(arrow.Parent.SpanStart, "arrow", "keep this => member on one line, or use a block body with return");
            }
        }

        private static void CheckCommentPlacement(SyntaxNode root, string text, string newline, bool test, Report report)
        {
            foreach (SyntaxNode node in root.DescendantNodes())
            {
                if (node is BaseTypeDeclarationSyntax type && !test)
                {
                    SyntaxTrivia first = type.OpenBraceToken.GetNextToken().LeadingTrivia.FirstOrDefault(t => !t.IsKind(SyntaxKind.WhitespaceTrivia));
                    if (IsComment(first) && StandsApart(text, first))
                        report(first.SpanStart, "comment-placement", "remove this comment about the whole type, or put the reason in docs/engineering");
                }

                if (node is not (BaseMethodDeclarationSyntax or
                                 BaseTypeDeclarationSyntax or
                                 DelegateDeclarationSyntax or
                                 LocalFunctionStatementSyntax or
                                 BasePropertyDeclarationSyntax { AccessorList: null })) continue;

                SyntaxTrivia attached = AttachedComment(node);
                if (attached.IsKind(SyntaxKind.None) || LabelsGroup(node)) continue;

                report(
                    attached.SpanStart,
                    "comment-placement",
                    "move this comment into the body next to the code it explains, or remove it if the code already says it",
                    MoveIntoBody(node, attached, text, newline));
            }
        }

        private static void CheckCommentText(SyntaxNode root, string text, Report report)
        {
            SyntaxTrivia previous = default;
            foreach (SyntaxTrivia comment in root.DescendantTrivia().Where(t => t.IsKind(SyntaxKind.SingleLineCommentTrivia)))
            {
                string body = comment.ToString()[2..].Trim();
                if (SentenceBreak().IsMatch(body.TrimEnd('.')))
                    report(comment.SpanStart, "comment-text", "say this in one sentence without periods");
                else if (body.EndsWith('.') && !body.EndsWith("..", StringComparison.Ordinal))
                {
                    report(
                        comment.SpanStart,
                        "comment-text",
                        "drop the period from this comment",
                        new StyleEdit(comment.SpanStart + comment.ToString().LastIndexOf('.'), 1, string.Empty));
                }

                if (!previous.IsKind(SyntaxKind.None) && IsNextCommentLine(text, previous, comment))
                    report(comment.SpanStart, "comment-text", "keep one comment line for one reason");

                previous = comment;
            }
        }

        private static void CheckNames(SyntaxNode root, Report report)
        {
            foreach (SyntaxNode node in root.DescendantNodes())
            {
                switch (node)
                {
                    case FieldDeclarationSyntax field when !IsNativeLayout(field) && field.Declaration.Type.ToString() != "DependencyProperty":
                        bool constant = field.Modifiers.Any(SyntaxKind.ConstKeyword);
                        bool isPrivate = !field.Modifiers.Any(m =>
                            m.Kind() is SyntaxKind.PublicKeyword or SyntaxKind.InternalKeyword or SyntaxKind.ProtectedKeyword);
                        foreach (var variable in field.Declaration.Variables)
                        {
                            if (constant)
                                Name(variable.Identifier, char.IsUpper, "start this constant with a capital letter");
                            else if (isPrivate)
                                Name(variable.Identifier, first => first == '_', "start this private field with an underscore and a lowercase letter");
                        }

                        break;
                    case MethodDeclarationSyntax method when !method.Modifiers.Any(SyntaxKind.ExternKeyword):
                        Name(method.Identifier, char.IsUpper, "start this method with a capital letter");
                        break;
                    case LocalFunctionStatementSyntax function:
                        Name(function.Identifier, char.IsUpper, "start this local function with a capital letter");
                        break;
                    case PropertyDeclarationSyntax property:
                        Name(property.Identifier, char.IsUpper, "start this property with a capital letter");
                        break;
                    case BaseTypeDeclarationSyntax type when !type.Modifiers.Any(SyntaxKind.PartialKeyword):
                        Name(type.Identifier, char.IsUpper, "start this type with a capital letter");
                        break;
                    case VariableDeclaratorSyntax { Parent.Parent: LocalDeclarationStatementSyntax local } variable when !local.IsConst:
                        Name(variable.Identifier, char.IsLower, "start this local variable with a lowercase letter");
                        break;
                    case ParameterSyntax parameter when parameter.FirstAncestorOrSelf<MethodDeclarationSyntax>()?.Modifiers.Any(SyntaxKind.ExternKeyword) != true &&
                                                        parameter.Parent?.Parent is not RecordDeclarationSyntax:
                        Name(parameter.Identifier, first => char.IsLower(first) || first == '_', "start this parameter with a lowercase letter");
                        break;
                }
            }

            void Name(SyntaxToken name, Func<char, bool> valid, string message)
            {
                string value = name.ValueText;
                if (value.Length > 0 && !valid(value[0]))
                    report(name.SpanStart, "name", message);
                else if (value.Length > 1 && value[0] == '_' && name.Parent is VariableDeclaratorSyntax && !char.IsLower(value[1]))
                    report(name.SpanStart, "name", message);
            }
        }

        private static bool IsNativeLayout(FieldDeclarationSyntax field) => field.Parent is StructDeclarationSyntax || (field.Parent is TypeDeclarationSyntax type && type.AttributeLists.ToString().Contains("StructLayout", StringComparison.Ordinal));

        private static void CheckPackedBlocks(SyntaxNode root, string text, Report report)
        {
            foreach (var block in root.DescendantNodes().OfType<BlockSyntax>())
            {
                if (block.Statements.Count < 2 ||
                    block.Parent is not (IfStatementSyntax or
                                         ElseClauseSyntax or
                                         CommonForEachStatementSyntax or
                                         ForStatementSyntax or
                                         WhileStatementSyntax)) continue;

                if (text.IndexOf('\n', block.SpanStart, block.Span.Length) < 0)
                    report(block.SpanStart, "packed-block", "put each statement of this block on its own line");
            }
        }

        private static void CheckEmptyRegions(SyntaxNode root, string text, Report report)
        {
            foreach (var region in root.DescendantNodes(descendIntoTrivia: true).OfType<RegionDirectiveTriviaSyntax>())
            {
                var end = region.GetRelatedDirectives().OfType<EndRegionDirectiveTriviaSyntax>().FirstOrDefault();
                if (end != null && string.IsNullOrWhiteSpace(text[region.FullSpan.End..end.SpanStart]))
                    report(region.SpanStart, "empty-region", "remove this empty region");
            }
        }

        private static bool StandsApart(string text, SyntaxTrivia comment)
        {
            int next = text.IndexOf('\n', comment.Span.End) + 1;
            int end = text.IndexOf('\n', next);
            string line = end < 0 ? string.Empty : text[next..end].Trim();
            return line.Length == 0 || line.StartsWith("#region", StringComparison.Ordinal);
        }

        private static void CheckMessagePeriods(SyntaxNode root, Report report)
        {
            foreach (ArgumentSyntax argument in root.DescendantNodes().OfType<ArgumentSyntax>())
            {
                bool message = argument.Parent?.Parent switch
                {
                    InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.Text: "_logger" } } } => true,
                    ObjectCreationExpressionSyntax o => o.Type.ToString().EndsWith("Exception", StringComparison.Ordinal),
                    _ => false,
                };
                if (!message) continue;

                foreach (ExpressionSyntax value in MessageValues(argument.Expression))
                {
                    SyntaxToken end = value switch
                    {
                        LiteralExpressionSyntax l when l.IsKind(SyntaxKind.StringLiteralExpression) => l.Token,
                        InterpolatedStringExpressionSyntax { Contents: [.., InterpolatedStringTextSyntax t] } => t.TextToken,
                        _ => default,
                    };
                    int period = value is LiteralExpressionSyntax ? end.Text.Length - 2 : end.Text?.Length - 1 ?? -1;
                    if (period < 0 || end.Text[period] != '.' || (period > 0 && end.Text[period - 1] == '.')) continue;

                    report(
                        end.SpanStart,
                        "message-period",
                        "end a log or exception message without a period",
                        new StyleEdit(end.SpanStart + period, 1, string.Empty));
                }
            }
        }

        private static bool IsPlainGetter(AccessorDeclarationSyntax accessor, AccessorListSyntax list)
        {
            return list is { Accessors.Count: 1, Parent: PropertyDeclarationSyntax { Initializer: null } or IndexerDeclarationSyntax } &&
                   accessor.IsKind(SyntaxKind.GetAccessorDeclaration) &&
                   accessor.AttributeLists.Count == 0 &&
                   accessor.Modifiers.Count == 0;
        }

        private static IEnumerable<ExpressionSyntax> MessageValues(ExpressionSyntax message) => message is ConditionalExpressionSyntax c ? MessageValues(c.WhenTrue).Concat(MessageValues(c.WhenFalse)) : [message];

        private static StyleEdit? MoveIntoBody(SyntaxNode node, SyntaxTrivia attached, string text, string newline)
        {
            SyntaxToken open = node switch
            {
                BaseMethodDeclarationSyntax { Body: not null } method => method.Body.OpenBraceToken,
                LocalFunctionStatementSyntax { Body: not null } local => local.Body.OpenBraceToken,
                _ => default,
            };
            if (open.IsKind(SyntaxKind.None) || !attached.IsKind(SyntaxKind.SingleLineCommentTrivia))
            {
                return null;
            }

            // Code after the brace would end up inside the moved comment
            int braceLineEnd = text.IndexOf('\n', open.Span.End);
            if (!string.IsNullOrWhiteSpace(braceLineEnd < 0 ? text[open.Span.End..] : text[open.Span.End..braceLineEnd]))
            {
                return null;
            }

            SyntaxTriviaList leading = node.GetLeadingTrivia();
            int index = leading.IndexOf(attached);
            int first = index;
            for (int i = index - 1; i >= 0; i--)
            {
                if (leading[i].IsKind(SyntaxKind.SingleLineCommentTrivia))
                {
                    first = i;
                }
                else if (leading[i].IsKind(SyntaxKind.EndOfLineTrivia) && i > 0 && leading[i - 1].IsKind(SyntaxKind.EndOfLineTrivia))
                {
                    break;
                }
                else if (!leading[i].IsKind(SyntaxKind.WhitespaceTrivia) && !leading[i].IsKind(SyntaxKind.EndOfLineTrivia))
                {
                    break;
                }
            }

            string bodyIndent = Indent(text, open.SpanStart) + "    ";
            var lines = leading
                .Skip(first)
                .Take(index - first + 1)
                .Where(t => t.IsKind(SyntaxKind.SingleLineCommentTrivia))
                .Select(t => bodyIndent + t.ToString());
            int start = text.LastIndexOf('\n', leading[first].SpanStart) + 1;
            int afterComment = text.IndexOf('\n', attached.Span.End) + 1;
            int openLineEnd = open.Span.End;
            string between = text[afterComment..openLineEnd];
            return new StyleEdit(start, openLineEnd - start, between + newline + string.Join(newline, lines));
        }

        private static SyntaxTrivia AttachedComment(SyntaxNode node)
        {
            SyntaxTriviaList leading = node.GetLeadingTrivia();
            int lineBreaks = 0;
            for (int i = leading.Count - 1; i >= 0; i--)
            {
                SyntaxTrivia trivia = leading[i];
                if (trivia.IsKind(SyntaxKind.EndOfLineTrivia))
                {
                    if (++lineBreaks > 1)
                    {
                        return default;
                    }
                }
                else if (trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) || trivia.IsKind(SyntaxKind.MultiLineCommentTrivia))
                {
                    return trivia;
                }
                else if (!trivia.IsKind(SyntaxKind.WhitespaceTrivia))
                {
                    return default;
                }
            }

            return default;
        }

        private static bool LabelsGroup(SyntaxNode node)
        {
            if (IsMultiLine(node) || node.Parent == null)
            {
                return false;
            }

            SyntaxNode next = node.Parent.ChildNodes().SkipWhile(n => n != node).Skip(1).FirstOrDefault();
            return next != null && next.GetType() == node.GetType() && BlankLinesBefore(next) == 0 && !IsMultiLine(next);
        }

        #endregion

        #region Tests

        private static void CheckTests(SyntaxNode root, string text, string newline, bool fixtures, Report report)
        {
            foreach (AttributeSyntax attribute in root.DescendantNodes().OfType<AttributeSyntax>())
            {
                if (attribute.Name.ToString() == "DataTestMethod")
                {
                    report(
                        attribute.SpanStart,
                        "tests",
                        "use [TestMethod]; DataRow works with it",
                        new StyleEdit(attribute.Name.SpanStart, attribute.Name.Span.Length, "TestMethod"));
                }
            }

            foreach (MethodDeclarationSyntax method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
            {
                var names = method.AttributeLists.SelectMany(l => l.Attributes).ToList();
                var typeNames = method.Parent is TypeDeclarationSyntax type ? type.AttributeLists.SelectMany(l => l.Attributes) : [];
                if (names.Any(a => a.Name.ToString() is "TestMethod" or "DataTestMethod") &&
                    !names.Concat(typeNames).Any(a => a.Name.ToString() == "TestCategory"))
                {
                    AttributeListSyntax marker = method.AttributeLists.First(l => l.Attributes.Any(a => a.Name.ToString() is "TestMethod" or "DataTestMethod"));
                    string insert = newline + Indent(text, marker.SpanStart) + "[TestCategory(\"Unit\")]";
                    report(method.Identifier.SpanStart, "tests", "add [TestCategory(\"Unit\")]", new StyleEdit(marker.Span.End, 0, insert));
                }
            }

            foreach (ClassDeclarationSyntax type in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
            {
                if (TrackerName().IsMatch(type.Identifier.Text))
                    report(type.Identifier.SpanStart, "tests", "name the test class for its subject, not an issue or review number");
            }

            if (!fixtures) return;

            static bool CoversDemo(SyntaxToken token) => token.Parent?.FirstAncestorOrSelf<MethodDeclarationSyntax>()?.ToString().Contains("DemoFixturePath(", StringComparison.Ordinal) == true;
            foreach (SyntaxToken token in root.DescendantTokens())
            {
                if ((token.IsKind(SyntaxKind.StringLiteralToken) || token.IsKind(SyntaxKind.InterpolatedStringTextToken)) && !CoversDemo(token))
                    CheckFixtureText(token.SpanStart, token.Text, report);
            }

            foreach (SyntaxTrivia trivia in root.DescendantTrivia().Where(IsComment))
                CheckFixtureText(trivia.SpanStart, trivia.ToString(), report);
        }

        private static void CheckFixtureText(int position, string text, Report report)
        {
            foreach (string word in _fixtureWords)
            {
                if (Regex.IsMatch(text, $@"(?<![A-Za-z0-9]){Regex.Escape(word)}(?![A-Za-z0-9])"))
                    report(position, "fixture", $"'{word}' is real-world filler; use the standard fixture set");
            }
        }

        #endregion

        private static bool IsNextCommentLine(string text, SyntaxTrivia previous, SyntaxTrivia next)
        {
            string between = text[previous.Span.End..next.SpanStart];
            return between.Count(c => c == '\n') == 1 &&
                   between.Trim().Length == 0 &&
                   Indent(text, previous.SpanStart) == Indent(text, next.SpanStart) &&
                   OwnLine(text, previous.SpanStart) &&
                   OwnLine(text, next.SpanStart);
        }

        private static bool OwnLine(string text, int position) => text[(text.LastIndexOf('\n', Math.Max(position - 1, 0)) + 1)..position].Trim().Length == 0;

        private static bool IsComment(SyntaxTrivia trivia) => trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) || trivia.IsKind(SyntaxKind.MultiLineCommentTrivia);

        private static string Indent(string text, int position)
        {
            int start = text.LastIndexOf('\n', Math.Max(position - 1, 0)) + 1;
            int end = start;
            while (end < text.Length && (text[end] == ' ' || text[end] == '\t'))
                end++;

            return text[start..end];
        }

        private static bool SameLine(SyntaxToken a, SyntaxToken b) => a.GetLocation().GetLineSpan().StartLinePosition.Line == b.GetLocation().GetLineSpan().EndLinePosition.Line;

        private static bool SameLine(SyntaxNode a, SyntaxNode b) => SameLine(a.GetFirstToken(), b.GetLastToken());

        [GeneratedRegex(@"\w[.!?]\s+[A-Z]")]
        private static partial Regex SentenceBreak();

        [GeneratedRegex(@"^(Issue|Review|Px|PX|Cx|CX)\d+")]
        private static partial Regex TrackerName();
    }
}
