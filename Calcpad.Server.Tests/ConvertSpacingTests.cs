using System.Text.RegularExpressions;
using Calcpad.Server.Services;
using Xunit;

namespace Calcpad.Server.Tests
{
    public class ConvertSpacingTests
    {
        [Theory]
        [InlineData("\n")]
        [InlineData("\r\n")]
        public async Task DisplayKeepsOneBlankLineBetweenResultsButNoneBeforeHeaders(string newline)
        {
            var source = string.Join(newline,
                "a = 1", "", " \t", "b = a + 2", "", "", "'<h4>Next</h4>'", "", "c = b + 3");

            var html = await new CalcpadService().ConvertAsync(source);

            var blanks = Regex.Matches(html, "<p>&nbsp;</p>");
            Assert.Equal(2, blanks.Count);
            Assert.InRange(blanks[0].Index, html.IndexOf("<var>a</var>", StringComparison.Ordinal), html.IndexOf("<var>b</var>", StringComparison.Ordinal));
            Assert.InRange(blanks[1].Index, html.IndexOf("<h4>Next</h4>", StringComparison.Ordinal), html.IndexOf("<var>c</var>", StringComparison.Ordinal));
            Assert.DoesNotContain("class=\"err\"", html);
        }

        [Fact]
        public async Task PrintKeepsExistingSpacingPipeline()
        {
            var source = "a = 1\n\n'<p class=\"mode-calcpad-spacer\">&nbsp;</p>'\nb = a + 2";

            var html = await new CalcpadService().ConvertAsync(source, forPrint: true);

            Assert.DoesNotContain("<p>&nbsp;</p>", html);
            Assert.Contains("<p class=\"mode-calcpad-spacer\">&nbsp;</p>", html);
        }
    }
}
