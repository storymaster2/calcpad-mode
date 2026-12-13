using System;
using System.Collections.Generic;

namespace Calcpad.Core
{
    // Shared with the highlighter so it recognizes the same worksheet syntax.
    internal static class WorksheetBlock
    {
        internal enum PartKind { Math, Text }

        internal readonly record struct Part(PartKind Kind, string Text, int Offset, int Length);
        internal readonly record struct Row(List<Part> Parts, string Directive, int Offset);

        internal static int OpeningBraceAt(ReadOnlySpan<char> text, int start)
        {
            const string keyword = "$block";
            if (!text[start..].StartsWith(keyword, StringComparison.OrdinalIgnoreCase))
                return -1;

            var pos = start + keyword.Length;
            while (pos < text.Length && text[pos] is ' ' or '\t')
                ++pos;

            return pos < text.Length && text[pos] == '{' ? pos : -1;
        }

        // Quotes are confined to a worksheet line; a doubled delimiter escapes itself.
        // A Unicode prime (′) is an identifier character, not a delimiter.
        internal static int QuoteEnd(ReadOnlySpan<char> text, int start)
        {
            var quote = text[start];
            for (var i = start + 1; i < text.Length; ++i)
            {
                if (text[i] is '\r' or '\n')
                    return i;
                if (text[i] != quote)
                    continue;
                if (i + 1 == text.Length || text[i + 1] != quote)
                    return i;
                ++i;
            }

            return text.Length;
        }

        internal static int TrackLine(ReadOnlySpan<char> text, int depth)
        {
            for (var i = 0; i < text.Length; ++i)
            {
                var c = text[i];
                if (c is '\'' or '"')
                    i = QuoteEnd(text, i);
                else if (depth > 0)
                {
                    if (c == '{')
                        ++depth;
                    else if (c == '}')
                        --depth;
                }
                else if (c == '$')
                {
                    var brace = OpeningBraceAt(text, i);
                    if (brace >= 0)
                    {
                        depth = 1;
                        i = brace;
                    }
                }
            }

            return depth;
        }

        internal static int ClosingBrace(ReadOnlySpan<char> text, int start)
        {
            var depth = 1;
            for (var i = start + 1; i < text.Length; ++i)
            {
                switch (text[i])
                {
                    case '\'': case '"':
                        i = QuoteEnd(text, i);
                        break;
                    case '{':
                        ++depth;
                        break;
                    case '}':
                        if (--depth == 0)
                            return i;
                        break;
                }
            }

            return -1;
        }

        internal static bool TryGetVisibility(string directive, out bool visible)
        {
            visible = directive.Equals("#show", StringComparison.OrdinalIgnoreCase);
            return visible || directive.Equals("#hide", StringComparison.OrdinalIgnoreCase);
        }

        internal static void CollectComments(string expression, int offset, List<(int Start, int Length)> comments)
        {
            var text = expression.AsSpan();
            if (!text.Contains("$block", StringComparison.OrdinalIgnoreCase))
                return;

            for (var i = 0; i < text.Length; ++i)
            {
                if (text[i] is '\'' or '"')
                {
                    i = QuoteEnd(text, i);
                    continue;
                }

                if (text[i] != '$')
                    continue;
                var brace = OpeningBraceAt(text, i);
                if (brace < 0)
                    continue;
                var end = ClosingBrace(text, brace);
                if (end < 0)
                    return;

                var bodyStart = brace + 1;
                foreach (var row in ReadRows(expression[bodyStart..end]))
                {
                    foreach (var part in row.Parts)
                    {
                        var start = offset + bodyStart + part.Offset;
                        if (part.Kind == PartKind.Text)
                            comments.Add((start, part.Length));
                        else
                            CollectComments(part.Text, start, comments);
                    }
                }

                i = end;
            }
        }

        internal static List<Row> ReadRows(string body)
        {
            var rows = new List<Row>();
            var parts = new List<Part>();
            var start = 0;
            var parens = 0;
            var brackets = 0;
            var braces = 0;

            for (var i = 0; i < body.Length; ++i)
            {
                var atRowLevel = parens == 0 && brackets == 0 && braces == 0;
                var c = body[i];
                if (c is '\'' or '"')
                {
                    var end = QuoteEnd(body, i);
                    if (atRowLevel)
                    {
                        AddMath(i);
                        var value = body[(i + 1)..end];
                        var delimiter = c.ToString();
                        start = end < body.Length && body[end] == c ? end + 1 : end;
                        parts.Add(new Part(PartKind.Text, value.Replace(delimiter + delimiter, delimiter), i, start - i));
                    }
                    // Let an unclosed comment's newline be processed as a row separator.
                    i = end < body.Length && body[end] != c ? end - 1 : end;
                    continue;
                }

                if (c == '\n' && i >= start + 2 && body.AsSpan(start, i - start).TrimEnd().EndsWith(" _"))
                    continue;

                if (atRowLevel && (c is ';' or '\n'))
                {
                    EndRow(i);
                    start = i + 1;
                    continue;
                }

                switch (c)
                {
                    case '(': ++parens; break;
                    case ')': --parens; break;
                    case '[': ++brackets; break;
                    case ']': --brackets; break;
                    case '{': ++braces; break;
                    case '}': --braces; break;
                }
            }

            EndRow(body.Length);
            return rows;

            void AddMath(int end)
            {
                var raw = body.AsSpan(start, end - start);
                var trimmed = raw.TrimStart();
                if (!trimmed.IsEmpty)
                {
                    var value = trimmed.TrimEnd();
                    parts.Add(new Part(PartKind.Math, value.ToString(), end - trimmed.Length, value.Length));
                }
            }

            void EndRow(int end)
            {
                AddMath(end);
                if (parts.Count == 0)
                    return;

                var first = parts[0];
                if (first.Kind == PartKind.Math && first.Text.StartsWith('#'))
                    rows.Add(new Row(parts, first.Text, first.Offset));
                else
                    rows.Add(new Row(parts, null, first.Offset));

                parts = [];
            }
        }
    }
}
