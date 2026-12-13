using System;
using System.Collections.Generic;

namespace Calcpad.Core
{
    internal static class KeywordOnlyArguments
    {
        internal sealed record Signature(int Start, int End, List<string> Parameters, int KeywordOnlyStart, string Error);

        internal static Signature ReadSignature(ReadOnlySpan<char> text, int open)
        {
            if (open < 0 || text[(open + 1)..].IndexOf('*') < 0)
                return null;

            int close = ClosingParen(text, open);
            if (close < 0 || !text[(close + 1)..].TrimStart().StartsWith("="))
                return null;

            var parts = SplitArguments(text[(open + 1)..close]);
            int marker = parts.IndexOf("*");
            if (marker < 0)
                return null;
            parts.RemoveAt(marker);
            var error = marker == parts.Count || parts.Contains("*")
                ? "Use one '*' separator followed by at least one keyword-only parameter."
                : null;
            if (error is null && parts.Contains(""))
                error = "A function parameter is missing beside the '*' separator.";
            return new Signature(open + 1, close, parts, marker, error);
        }

        internal static int ClosingParen(ReadOnlySpan<char> text, int open)
        {
            int depth = 1;
            for (int i = open + 1; i < text.Length; ++i)
            {
                if (text[i] is '\'' or '"')
                    i = WorksheetBlock.QuoteEnd(text, i);
                else if (text[i] == '(')
                    ++depth;
                else if (text[i] == ')' && --depth == 0)
                    return i;
            }
            return -1;
        }

        private static List<string> SplitArguments(ReadOnlySpan<char> text, List<int> offsets = null)
        {
            var parts = new List<string>();
            if (text.Trim().IsEmpty)
                return parts;
            int depth = 0, start = 0;
            for (int i = 0; i < text.Length; ++i)
            {
                switch (text[i])
                {
                    case '\'': case '"':
                        i = WorksheetBlock.QuoteEnd(text, i);
                        break;
                    case '(': case '[': case '{':
                        ++depth;
                        break;
                    case ')': case ']': case '}':
                        --depth;
                        break;
                    case ';' when depth == 0:
                        offsets?.Add(i - text[start..i].TrimStart().Length);
                        parts.Add(text[start..i].Trim().ToString());
                        start = i + 1;
                        break;
                }
            }
            offsets?.Add(text.Length - text[start..].TrimStart().Length);
            parts.Add(text[start..].Trim().ToString());
            return parts;
        }

        internal static List<(int Name, int EqualsSign)> KeywordOffsets(ReadOnlySpan<char> text)
        {
            var starts = new List<int>();
            var arguments = SplitArguments(text, starts);
            var keywords = new List<(int, int)>();
            for (int i = 0; i < arguments.Count; ++i)
            {
                int equals = TopLevelEquals(arguments[i]);
                if (equals > 0)
                    keywords.Add((starts[i], starts[i] + equals));
            }
            return keywords;
        }

        internal static string Bind(string function, ReadOnlySpan<char> text, int count,
            int keywordOnlyStart, Func<int, string> parameterName, IReadOnlyList<string> defaults,
            out string[] values, string[] labels = null)
        {
            values = new string[count];
            int positionalCount = 0;
            bool seenKeyword = false;
            foreach (var argument in SplitArguments(text))
            {
                int index;
                string value;
                // A top-level name=value starts with a bare identifier, not a nested expression.
                int equals = TopLevelEquals(argument);
                var name = equals < 0 ? "" : argument[..equals].TrimEnd();
                if (equals >= 0)
                {
                    seenKeyword = true;
                    for (index = 0; index < count; ++index)
                        if (string.Equals(name, parameterName(index), StringComparison.OrdinalIgnoreCase))
                            break;

                    if (index == count)
                        return $"Function '{function}' has no parameter named '{name}'.";
                    value = argument[(equals + 1)..].TrimStart();
                    if (labels is not null)
                        labels[index] = parameterName(index);
                }
                else
                {
                    if (seenKeyword)
                        return $"Positional arguments must precede keyword arguments in '{function}'.";
                    if (positionalCount == keywordOnlyStart)
                        return $"Parameter '{parameterName(keywordOnlyStart)}' in '{function}' must be passed by name.";
                    index = positionalCount++;
                    value = argument;
                }

                if (value.Length == 0)
                    return $"No value supplied for parameter '{parameterName(index)}' in '{function}'.";
                if (values[index] is not null)
                    return $"Parameter '{parameterName(index)}' was supplied more than once in '{function}'.";
                values[index] = value;
            }

            for (int i = 0; i < count; ++i)
            {
                if (values[i] is null && defaults?[i] is null)
                    return i < keywordOnlyStart
                        ? $"Missing required parameter '{parameterName(i)}' in '{function}'."
                        : $"Missing required keyword argument '{parameterName(i)}' in '{function}'.";
            }
            return null;
        }

        private static int TopLevelEquals(ReadOnlySpan<char> text)
        {
            int depth = 0;
            for (int i = 0; i < text.Length; ++i)
            {
                switch (text[i])
                {
                    case '\'': case '"':
                        i = WorksheetBlock.QuoteEnd(text, i);
                        break;
                    case '(': case '[': case '{':
                        ++depth;
                        break;
                    case ')': case ']': case '}':
                        --depth;
                        break;
                    case '=' when depth == 0:
                        return i;
                }
            }
            return -1;
        }
    }
}
