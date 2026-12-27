using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace DisplayProfileManager.SourceStyle
{
    internal static partial class CSharpStyle
    {
        private static void CheckWidth(SyntaxNode root, string text, string newline, Report report)
        {
            var arrows = root.DescendantNodes()
                .Where(n => ArrowBody(n) != null && SameLine(AfterAttributes(n), n.GetLastToken()))
                .Select(n => LineStart(text, AfterAttributes(n).SpanStart))
                .ToHashSet();
            var wide = new HashSet<int>();
            for (int start = 0; start < text.Length;)
            {
                int end = text.IndexOf('\n', start);
                end = end < 0 ? text.Length : end;
                if (text.AsSpan(start, end - start).TrimEnd('\r').Length > LimitAt(start))
                    wide.Add(start);
                start = end + 1;
            }

            var split = new HashSet<int>();
            foreach (SyntaxNode node in root.DescendantNodes(n => n is not InterpolatedStringExpressionSyntax))
            {
                if (node.Span.IsEmpty) continue;

                int line = LineStart(text, node is MemberDeclarationSyntax or LocalFunctionStatementSyntax ? AfterAttributes(node).SpanStart : node.SpanStart);
                if (!wide.Contains(line) || split.Contains(line)) continue;

                StyleEdit? edit = SplitWide(node, text, newline);
                if (edit == null || LineStart(text, edit.Value.Start) != line) continue;

                split.Add(line);
                report(node.SpanStart, "width", $"split this; the line passes {LimitAt(line)} columns", edit);
            }

            foreach (int start in wide.Except(split))
            {
                int end = text.IndexOf('\n', start);
                end = end < 0 ? text.Length : end;
                var line = TextSpan.FromBounds(start, end > start && text[end - 1] == '\r' ? end - 1 : end);
                int values = root.DescendantNodes(line, n => !IsPlainValue(n)).Where(IsPlainValue).Sum(v => v.Span.Intersection(line)?.Length ?? 0);
                bool holdsList = root.DescendantNodes(line).OfType<CollectionExpressionSyntax>().Any(l => l.Elements.Count > 1 && line.Contains(l.Span));
                if (holdsList || line.Length - values > LimitAt(start))
                    report(start, "width", $"split this by hand; the line passes {LimitAt(start)} columns");
            }

            int LimitAt(int start) => arrows.Contains(start) ? ArrowWrapWidth : WrapWidth;
        }

        private static bool IsPlainValue(SyntaxNode node)
        {
            return node switch
            {
                InterpolatedStringExpressionSyntax or LiteralExpressionSyntax => true,
                ConstantPatternSyntax c => IsPlainValue(c.Expression),
                RelationalPatternSyntax r => IsPlainValue(r.Expression),
                ParenthesizedPatternSyntax p => IsPlainValue(p.Pattern),
                BinaryPatternSyntax b => IsPlainValue(b.Left) && IsPlainValue(b.Right),
                _ => false,
            };
        }

        private static void CheckListLines(SyntaxNode root, string text, string newline, Report report)
        {
            foreach (SyntaxNode node in root.DescendantNodes())
            {
                (SyntaxToken open, SyntaxNode[] items) = ListItems(node);
                if (items.Length < 2) continue;

                bool firstDown = !SameLine(open, items[0].GetFirstToken());
                bool anyDown = firstDown || items.Skip(1).Any(i => !SameLine(i.GetFirstToken().GetPreviousToken(), i.GetFirstToken()));
                bool allDown = firstDown && items.Skip(1).All(i => !SameLine(i.GetFirstToken().GetPreviousToken(), i.GetFirstToken()));
                if (!anyDown || allDown || items.Any(i => !SameLine(i, i)) || HasTrivia(open, items[^1].GetLastToken())) continue;

                report(items[0].SpanStart, "list-lines", "put every item of a split list on its own line", SplitList(open, items, text, newline));
            }
        }

        private static void CheckSiblings(SyntaxNode root, string text, string newline, Report report)
        {
            foreach (BaseMethodDeclarationSyntax method in root.DescendantNodes().OfType<BaseMethodDeclarationSyntax>())
            {
                ParameterListSyntax list = method.ParameterList;
                if (!SameLine(list, list) || !FollowsSplitSibling(method, text) || HasTrivia(list.OpenParenToken, list.CloseParenToken)) continue;

                report(
                    list.SpanStart,
                    "siblings",
                    "split this list like the overload or native declaration beside it",
                    SplitList(list.OpenParenToken, [.. list.Parameters], text, newline));
            }
        }

        private static bool FollowsSplitSibling(SyntaxNode node, string text)
        {
            if (node is not BaseMethodDeclarationSyntax
            {
                ExpressionBody: null,
                ParameterList.Parameters.Count: >= 3,
                Parent: TypeDeclarationSyntax type
            } method)
            {
                return false;
            }

            int index = type.Members.IndexOf(method);
            var nativeRun = type.Members.Take(index).Reverse().TakeWhile(IsNative).Concat(type.Members.Skip(index + 1).TakeWhile(IsNative));
            var overloads = type.Members.OfType<BaseMethodDeclarationSyntax>().Where(m => m != method && MemberName(m) == MemberName(method));
            return (IsNative(method) ? nativeRun.Concat(overloads) : overloads)
                .OfType<BaseMethodDeclarationSyntax>()
                .Any(m => m.ExpressionBody == null && m.ParameterList.Parameters.Count >= 2 && HeaderWidth(m, text) > WrapWidth);
        }

        private static bool IsNative(MemberDeclarationSyntax member) => member is MethodDeclarationSyntax m && m.Modifiers.Any(SyntaxKind.ExternKeyword);

        private static string MemberName(BaseMethodDeclarationSyntax member)
        {
            return member switch
            {
                MethodDeclarationSyntax m => m.Identifier.Text,
                ConstructorDeclarationSyntax c => c.Identifier.Text,
                _ => string.Empty,
            };
        }

        private static int HeaderWidth(BaseMethodDeclarationSyntax method, string text)
        {
            SyntaxToken first = AfterAttributes(method);
            string header = text[first.SpanStart..method.ParameterList.Span.End];
            return Column(text, first.SpanStart) +
                   System.Text.RegularExpressions.Regex.Replace(header.Replace("(\n", "("), @"\s*\n\s*", " ").Length +
                   (method.Body == null && method.ExpressionBody == null ? 1 : 0);
        }

        private static void CheckEmptyBodies(SyntaxNode root, string text, string newline, Report report)
        {
            foreach (BlockSyntax body in root.DescendantNodes().OfType<BlockSyntax>())
            {
                if (body.Statements.Count > 0 ||
                    body.Parent is not (BaseMethodDeclarationSyntax or
                                        LocalFunctionStatementSyntax or
                                        AccessorDeclarationSyntax or
                                        AnonymousFunctionExpressionSyntax)) continue;

                SyntaxToken before = body.OpenBraceToken.GetPreviousToken();
                bool ownLine = body.Parent is ConstructorDeclarationSyntax { Initializer: { } initializer } && !SameLine(initializer, initializer);
                if ((SameLine(before, body.OpenBraceToken) != ownLine && SameLine(body, body)) || HasTrivia(before, body.CloseBraceToken)) continue;

                report(
                    body.SpanStart,
                    "empty-body",
                    ownLine
                        ? "write an empty body as { } on its own line below a split constructor call"
                        : "write an empty body as { } on the line of its header",
                    new StyleEdit(before.Span.End, body.Span.End - before.Span.End, ownLine ? newline + Indent(text, body.Parent.SpanStart) + "{ }" : " { }"));
            }
        }

        private static StyleEdit? SplitWide(SyntaxNode node, string text, string newline)
        {
            if (!SameLine(node, node) &&
                node is not (BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax or TypeDeclarationSyntax or IfStatementSyntax))
            {
                return null;
            }

            switch (node)
            {
                case IfStatementSyntax { Else: null } s when IsEscape(s.Statement) &&
                                                             SameLine(s, s) &&
                                                             !HasTrivia(s.CloseParenToken, s.Statement.GetFirstToken()) &&
                                                             LineWidth(text, s.CloseParenToken) <= WrapWidth:
                    return new StyleEdit(
                        s.CloseParenToken.Span.End,
                        s.Statement.SpanStart - s.CloseParenToken.Span.End,
                        newline + Indent(text, s.SpanStart) + "    ");
                case MethodDeclarationSyntax { ExpressionBody: not null } m:
                    return ToBlock(m, m.ExpressionBody, m.SemicolonToken, IsStatementBody(m.ReturnType, m.Modifiers), text, newline);
                case LocalFunctionStatementSyntax { ExpressionBody: not null } f:
                    return ToBlock(f, f.ExpressionBody, f.SemicolonToken, IsStatementBody(f.ReturnType, f.Modifiers), text, newline);
                case ConstructorDeclarationSyntax { ExpressionBody: not null } c:
                    return ToBlock(c, c.ExpressionBody, c.SemicolonToken, true, text, newline);
                case PropertyDeclarationSyntax { ExpressionBody: not null } p:
                    return ToGetter(p, text, newline);
                case AccessorDeclarationSyntax { ExpressionBody: not null } a:
                    return ToBlock(a, a.ExpressionBody, a.SemicolonToken, !a.IsKind(SyntaxKind.GetAccessorDeclaration), text, newline);
                case BinaryExpressionSyntax b when IsLogical(b) && !IsLogical(b.Parent):
                case BinaryExpressionSyntax { RawKind: (int)SyntaxKind.BitwiseOrExpression } when !node.Parent.IsKind(SyntaxKind.BitwiseOrExpression):
                case BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } when !node.Parent.IsKind(SyntaxKind.AddExpression) && JoinsText(node):
                    return SplitOperands((BinaryExpressionSyntax)node, text, newline);
                case BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression, Parent: not ParenthesizedExpressionSyntax } c when
                    !node.Parent.IsKind(SyntaxKind.CoalesceExpression) && !HasTrivia(c.GetFirstToken(), c.GetLastToken()):
                    return SplitCoalesce(c, text, newline);
                case SwitchExpressionSyntax { Arms.Count: >= 2 } w when !HasTrivia(w.OpenBraceToken, w.CloseBraceToken):
                    return OpenBraces(w.OpenBraceToken, w.CloseBraceToken, w.Arms, ",", text, newline);
                case PropertyPatternClauseSyntax { Subpatterns.Count: >= 2 } r when !HasTrivia(r.OpenBraceToken, r.CloseBraceToken):
                    return OpenBraces(r.OpenBraceToken, r.CloseBraceToken, r.Subpatterns, ",", text, newline);
                case ConditionalExpressionSyntax c when !HasTrivia(c.GetFirstToken(), c.GetLastToken()):
                    string inner = newline + Indent(text, c.SpanStart) + "    ";
                    return new StyleEdit(c.Condition.Span.End, c.Span.End - c.Condition.Span.End, $"{inner}? {c.WhenTrue}{inner}: {c.WhenFalse}");
                case BinaryPatternSyntax { Parent: not BinaryPatternSyntax } p when !IsPlainValue(p) && !HasTrivia(p.GetFirstToken(), p.GetLastToken()):
                    return SplitPattern(p, text, newline);
                case InitializerExpressionSyntax { Expressions.Count: >= 2 } i when !HasTrivia(i.OpenBraceToken, i.CloseBraceToken):
                    return OpenBraces(i.OpenBraceToken, i.CloseBraceToken, i.Expressions, ",", text, newline);
                case CollectionExpressionSyntax { Elements.Count: >= 2 } l when !HasTrivia(l.OpenBracketToken, l.CloseBracketToken):
                    return OpenBraces(l.OpenBracketToken, l.CloseBracketToken, l.Elements, ",", text, newline);
                case BlockSyntax { Parent: AnonymousFunctionExpressionSyntax, Statements.Count: > 0 } b when !HasTrivia(b.OpenBraceToken, b.CloseBraceToken):
                    return OpenBraces(b.OpenBraceToken, b.CloseBraceToken, b.Statements, string.Empty, text, newline);
                case ArgumentListSyntax { Parent: ObjectCreationExpressionSyntax { Initializer: { Expressions.Count: >= 2 } braces } } when SameLine(
                    braces,
                    braces):
                    return null;
                case InvocationExpressionSyntax i when IsChainEnd(i):
                    return SplitChain(i, text, newline);
            }

            (SyntaxToken open, SyntaxNode[] items) = ListItems(node);
            return items.Length < 2 ||
                   !SplitsInLambda(node, items.Length, text) ||
                   !SameLine(open, items[^1].GetLastToken()) ||
                   HasTrivia(open, items[^1].GetLastToken())
                ? null
                : SplitList(open, items, text, newline);
        }

        private static bool SplitsInLambda(SyntaxNode list, int count, string text)
        {
            var lambda = list.Ancestors().OfType<AnonymousFunctionExpressionSyntax>().FirstOrDefault();
            if (lambda is not { Block: null } || LineStart(text, lambda.SpanStart) != LineStart(text, list.SpanStart))
            {
                return true;
            }

            bool startsLine = lambda.SpanStart == LineStart(text, lambda.SpanStart) + Indent(text, lambda.SpanStart).Length;
            return lambda.Span.End == list.Span.End && (startsLine || count >= 4);
        }

        private static (SyntaxToken Open, SyntaxNode[] Items) ListItems(SyntaxNode node)
        {
            return node switch
            {
                ParameterListSyntax { Parent: not (AnonymousFunctionExpressionSyntax or FunctionPointerTypeSyntax) } p => (p.OpenParenToken, [.. p.Parameters]),
                ArgumentListSyntax a => (a.OpenParenToken, [.. a.Arguments]),
                _ => (default, []),
            };
        }

        private static StyleEdit SplitList(SyntaxToken open, SyntaxNode[] items, string text, string newline)
        {
            string line = newline + Indent(text, open.SpanStart) + "    ";
            return new StyleEdit(open.Span.End, items[^1].Span.End - open.Span.End, line + string.Join("," + line, items.Select(i => i.ToString())));
        }

        private static StyleEdit SplitPattern(BinaryPatternSyntax pattern, string text, string newline)
        {
            var parts = new List<string>();
            PatternSyntax rest = pattern;
            while (rest is BinaryPatternSyntax part && part.OperatorToken.Text == pattern.OperatorToken.Text)
            {
                parts.Insert(0, part.Right.ToString());
                rest = part.Left;
            }

            parts.Insert(0, rest.ToString());
            string column = newline + new string(' ', Column(text, pattern.SpanStart));
            return new StyleEdit(pattern.SpanStart, pattern.Span.Length, string.Join($" {pattern.OperatorToken.Text}{column}", parts));
        }

        private static StyleEdit? OpenBraces(SyntaxToken open, SyntaxToken close, IEnumerable<SyntaxNode> items, string separator, string text, string newline)
        {
            if (HasTrivia(open.GetPreviousToken(), close))
            {
                return null;
            }

            int before = open.GetPreviousToken().Span.End;
            string line = newline + Indent(text, open.SpanStart);
            return new StyleEdit(before, close.Span.End - before, $"{line}{open}{line}    {string.Join(separator + line + "    ", items)}{line}{close}");
        }

        private static StyleEdit SplitCoalesce(BinaryExpressionSyntax chain, string text, string newline)
        {
            var operands = new List<string> { chain.Left.ToString() };
            ExpressionSyntax rest = chain.Right;
            while (rest is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression } part)
            {
                operands.Add(part.Left.ToString());
                rest = part.Right;
            }

            operands.Add(rest.ToString());
            string separator = newline + Indent(text, chain.SpanStart) + "    ?? ";
            return new StyleEdit(chain.SpanStart, chain.Span.Length, string.Join(separator, operands));
        }

        private static StyleEdit? SplitOperands(BinaryExpressionSyntax chain, string text, string newline)
        {
            if (HasTrivia(chain.GetFirstToken(), chain.GetLastToken()))
            {
                return null;
            }

            var operands = new List<string>();
            SyntaxKind kind = chain.Kind();
            ExpressionSyntax rest = chain;
            while (rest is BinaryExpressionSyntax part && part.IsKind(kind))
            {
                operands.Insert(0, part.Right.ToString());
                rest = part.Left;
            }

            operands.Insert(0, rest.ToString());
            return new StyleEdit(
                chain.SpanStart,
                chain.Span.Length,
                string.Join($" {chain.OperatorToken.Text}{newline}{new string(' ', Column(text, chain.SpanStart))}", operands));
        }

        private static bool IsChainEnd(InvocationExpressionSyntax call) => call.Parent is not MemberAccessExpressionSyntax && ChainDots(call).Count >= 2;

        private static List<SyntaxToken> ChainDots(InvocationExpressionSyntax call)
        {
            var dots = new List<SyntaxToken>();
            ExpressionSyntax current = call;
            while (current is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax access })
            {
                dots.Insert(0, access.OperatorToken);
                current = access.Expression;
            }

            return dots;
        }

        private static StyleEdit? SplitChain(InvocationExpressionSyntax call, string text, string newline)
        {
            List<SyntaxToken> dots = ChainDots(call);
            if (HasTrivia(call.GetFirstToken(), call.GetLastToken()))
            {
                return null;
            }

            string line = newline + Indent(text, call.SpanStart) + "    ";
            IEnumerable<string> links = dots.Select((dot, i) => text[dot.SpanStart..(i + 1 < dots.Count ? dots[i + 1].SpanStart : call.Span.End)]);
            return new StyleEdit(dots[0].SpanStart, call.Span.End - dots[0].SpanStart, line + string.Join(line, links));
        }

        private static bool JoinsText(SyntaxNode sum) => sum.DescendantNodes().Any(n => n is InterpolatedStringExpressionSyntax || n.IsKind(SyntaxKind.StringLiteralExpression));

        private static bool IsStatementBody(TypeSyntax returnType, SyntaxTokenList modifiers)
        {
            string type = returnType.ToString();
            return type == "void" || (modifiers.Any(SyntaxKind.AsyncKeyword) && (type[(type.LastIndexOf('.') + 1)..] is "Task" or "ValueTask"));
        }

        private static StyleEdit? ToBlock(SyntaxNode member, ArrowExpressionClauseSyntax arrow, SyntaxToken end, bool statement, string text, string newline)
        {
            SyntaxToken before = arrow.ArrowToken.GetPreviousToken();
            if (!SameLine(before, end) || HasTrivia(before, end))
            {
                return null;
            }

            string indent = newline + Indent(text, before.SpanStart);
            string keyword = statement || arrow.Expression is ThrowExpressionSyntax ? string.Empty : "return ";
            return new StyleEdit(before.Span.End, end.Span.End - before.Span.End, $"{indent}{{{indent}    {keyword}{arrow.Expression};{indent}}}");
        }

        private static StyleEdit? ToGetter(PropertyDeclarationSyntax property, string text, string newline)
        {
            SyntaxToken before = property.ExpressionBody.ArrowToken.GetPreviousToken();
            if (!SameLine(before, property.SemicolonToken) || HasTrivia(before, property.SemicolonToken))
            {
                return null;
            }

            string indent = newline + Indent(text, before.SpanStart);
            string keyword = property.ExpressionBody.Expression is ThrowExpressionSyntax ? string.Empty : "return ";
            string body = $"{indent}    get{indent}    {{{indent}        {keyword}{property.ExpressionBody.Expression};{indent}    }}";
            return new StyleEdit(before.Span.End, property.SemicolonToken.Span.End - before.Span.End, $"{indent}{{{body}{indent}}}");
        }

        private static bool HasTrivia(SyntaxToken first, SyntaxToken last)
        {
            var span = TextSpan.FromBounds(first.Span.End, last.SpanStart);
            return !span.IsEmpty &&
                   first.SyntaxTree.GetRoot().DescendantTrivia(span, descendIntoTrivia: true).Any(t => span.Contains(t.Span) && IsCommentOrDirective(t));
        }

        private static int LineStart(string text, int position) => text.LastIndexOf('\n', Math.Max(position - 1, 0)) + 1;
    }
}
