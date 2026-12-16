using System.Reflection;
using Calcpad.Core;

namespace Calcpad.Tests;

public class HeadingCheckIconTests
{
    private static string Apply(string html) => (string)typeof(ExpressionParser)
        .GetMethod("AddHeadingCheckIcons", BindingFlags.NonPublic | BindingFlags.Static)!
        .Invoke(null, [html])!;

    [Fact]
    public void NestedSectionsPropagateFailuresAndStopAtPeerHeadings()
    {
        var html = "<h1>Parent</h1><span class='ok'>pass</span><h2>Child</h2>" +
            "<span class=\"err\">fail</span><h1>Next</h1><span class=\"ok\">pass</span>";
        Assert.Equal("<h1>Parent <span class=\"err cpd-heading-status\">✖</span></h1><span class='ok'>pass</span>" +
            "<h2>Child <span class=\"err cpd-heading-status\">✖</span></h2><span class=\"err\">fail</span>" +
            "<h1>Next <span class=\"ok cpd-heading-status\">✔</span></h1><span class=\"ok\">pass</span>", Apply(html));
    }

    [Fact]
    public void IgnoresCommentsAndNonSpanErrors()
    {
        Assert.Equal("<h1>Empty</h1><!-- <span class='err'> -->" +
            "<b class='err'>warning</b><script>\"<span class='ok'>\"</script>",
            Apply("<h1>Empty</h1><!-- <span class='err'> -->" +
            "<b class='err'>warning</b><script>\"<span class='ok'>\"</script>"));
    }

    [Fact]
    public void ParserAddsIconToRenderedHeading()
    {
        var parser = new ExpressionParser();
        parser.Parse("'<h1>Check</h1>\n'<span class=\"ok\">OK</span>", true, false);
        Assert.Contains("<h1>Check <span class=\"ok cpd-heading-status\">✔</span></h1>", parser.HtmlResult);
    }
}
