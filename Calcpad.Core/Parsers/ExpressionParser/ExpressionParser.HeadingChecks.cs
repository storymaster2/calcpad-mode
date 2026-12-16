using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Calcpad.Core
{
    public partial class ExpressionParser
    {
        // A section includes nested headings, and ends at the next heading of
        // the same or higher level. Insert from the end to preserve offsets.
        private static string AddHeadingCheckIcons(string html)
        {
            var tags = Regex.Matches(html, @"<!--[\s\S]*?-->|<(script|style)\b[^>]*>[\s\S]*?</\1\s*>|<(?<end>/)?(?<tag>h[1-6]|span)\b(?<attrs>(?:""[^""]*""|'[^']*'|[^'"">])*)>", RegexOptions.IgnoreCase);
            var sections = new List<(int level, int insertAt, int status)>();
            var active = new List<int>();
            foreach (Match tag in tags)
            {
                var name = tag.Groups["tag"].Value.ToLowerInvariant();
                if (name.Length == 0) continue;
                var closing = tag.Groups["end"].Success;
                if (name[0] == 'h')
                {
                    var level = name[1] - '0';
                    if (!closing)
                    {
                        while (active.Count > 0 && sections[active[^1]].level >= level)
                            active.RemoveAt(active.Count - 1);
                        sections.Add((level, -1, 0));
                        active.Add(sections.Count - 1);
                    }
                    else if (active.Count > 0 && sections[active[^1]].level == level)
                    {
                        var index = active[^1];
                        var section = sections[index];
                        sections[index] = (section.level, tag.Index, section.status);
                    }
                    continue;
                }
                if (closing) continue;
                var classes = Regex.Match(tag.Groups["attrs"].Value, "\\bclass\\s*=\\s*(?:\"([^\"]*)\"|'([^']*)'|([^\\s>]+))", RegexOptions.IgnoreCase);
                if (!classes.Success) continue;
                var value = classes.Groups[1].Success ? classes.Groups[1].Value : classes.Groups[2].Success ? classes.Groups[2].Value : classes.Groups[3].Value;
                var status = 0;
                foreach (var cls in value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries))
                    if (cls == "err") status = 2;
                    else if (cls == "ok" && status == 0) status = 1;
                foreach (var index in active)
                {
                    var section = sections[index];
                    sections[index] = (section.level, section.insertAt, Math.Max(section.status, status));
                }
            }
            var result = new StringBuilder(html);
            for (var i = sections.Count - 1; i >= 0; i--)
            {
                var section = sections[i];
                if (section.insertAt < 0 || section.status == 0) continue;
                result.Insert(section.insertAt, section.status == 2
                    ? " <span class=\"err cpd-heading-status\">✖</span>"
                    : " <span class=\"ok cpd-heading-status\">✔</span>");
            }
            return result.ToString();
        }
    }
}
