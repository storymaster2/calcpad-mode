using Calcpad.Core;
using Calcpad.Highlighter.ContentResolution;
using Calcpad.Highlighter.Linter;
using Xunit;

namespace Calcpad.Server.Tests;

public class KeywordOnlyFunctionTests
{
    private const string Definition = "score(x; *; f\u2032_c; extra = 2) = 100*x + 10*f\u2032_c + extra";

    [Theory]
    [InlineData("score(1; f\u2032_c = 3)", "132")]
    [InlineData("score(extra = 4; F\u2032_c = 3; x = 1)", "134")]
    [InlineData("score(1; f\u2032_c = score(0; f\u2032_c = 3))", "422")]
    public void BindsNamedArgumentsWithoutShiftingPositionalSlots(string call, string expected)
    {
        var parser = new MathParser(new MathSettings());
        parser.Parse(Definition);
        parser.Calculate();
        parser.Parse(call);
        parser.Calculate();

        Assert.Equal(expected, parser.ResultAsVal);
    }

    [Fact]
    public void OutputShowsOnlySuppliedArgumentsAndKeepsThemInTheEquationCache()
    {
        var parser = new MathParser(new MathSettings());
        parser.Parse("ordinary(x; y = 2) = x + y");
        parser.Calculate();
        parser.Parse(Definition);
        parser.Calculate();

        parser.Parse("ordinary(1) + ordinary(1; 2) + ordinary(y = 2; x = 2) + " +
            "score(1; f\u2032_c = ordinary(1; y = 4)) + score(1; f\u2032_c = 5; extra = 2)");
        var cache = parser.WriteEquationToCache();
        parser.Parse("1");
        Assert.True(parser.ReadEquationFromCache(cache));
        parser.Calculate();

        var output = parser.ToString().Replace("\u200A", "");
        Assert.Contains("ordinary(1)", output);
        Assert.Contains("ordinary(1; 2)", output);
        Assert.Contains("ordinary(x = 2; y = 2)", output);
        Assert.Contains("score(1; f\u2032_c = ordinary(1; y = 4))", output);
        Assert.Contains("score(1; f\u2032_c = 5; extra = 2)", output);
        Assert.Equal("314", parser.ResultAsVal);
        Assert.Contains("</var> = ", parser.ToHtml());
        System.Xml.Linq.XElement.Parse("<root xmlns:m=\"http://schemas.openxmlformats.org/officeDocument/2006/math\" " +
            "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">" +
            parser.ToXml() + "</root>");
    }

    [Theory]
    [InlineData("optional()", "optional() = 5")]
    [InlineData("result = optional(offset = 2)", "result = optional(offset = 2) = 5")]
    [InlineData("optional(offset = baseline)", "optional(offset = baseline) = optional(offset = 3) = 6")]
    public void OutputHidesOmittedDefaultsInSymbolicAndSubstitutedCalls(string call, string expected)
    {
        var parser = new MathParser(new MathSettings { Substitute = true });
        parser.Parse("baseline = 3");
        parser.Calculate();
        parser.Parse("optional(*; amount = baseline; offset = 2) = amount + offset");
        parser.Calculate();

        parser.Parse(call);
        parser.Calculate();

        Assert.Equal(expected, parser.ToString().Replace("\u200A", ""));
        Assert.DoesNotContain("<var>amount</var>", parser.ToHtml());
    }

    [Theory]
    [InlineData("score(1; 3)", "must be passed by name")]
    [InlineData("score(1)", "Missing required keyword argument")]
    [InlineData("score(f\u2032_c = 3; 1)", "Positional arguments must precede")]
    [InlineData("score(1; x = 2; f\u2032_c = 3)", "supplied more than once")]
    [InlineData("score(1; f\u2032_c = 2; f\u2032_c = 3)", "supplied more than once")]
    [InlineData("score(1; typo = 3)", "no parameter named 'typo'")]
    public void EngineAndLinterRejectTheSameInvalidCalls(string call, string error)
    {
        var source = Definition + "\n" + call;
        var parser = new ExpressionParser();
        parser.Parse(source);
        Assert.Equal(1, parser.EngineErrorCount);
        Assert.Contains(error, System.Net.WebUtility.HtmlDecode(parser.HtmlResult));

        var staged = new ContentResolver().GetStagedContent(source);
        var diagnostic = Assert.Single(new CalcpadLinter().Lint(staged).Diagnostics,
            d => d.Code == "CPD-3316");
        Assert.Contains(error, diagnostic.Message);
        Assert.Equal(1, diagnostic.Line);
    }

    [Fact]
    public void ABlockWithOnlyRequiredKeywordsNeedsNoDefaults()
    {
        const string source = """
            score(*; x) = $block{
                'Double x,'2*x;
            }
            score(x = 6)
            """;

        var parser = new ExpressionParser();
        parser.Parse(source);
        Assert.Equal(0, parser.EngineErrorCount);
        Assert.Contains(" = 12</span>", parser.HtmlResult);

        var staged = new ContentResolver().GetStagedContent(source);
        var function = Assert.Single(staged.Stage3.FunctionsWithParams);
        Assert.Equal(0, function.KeywordOnlyStart);
        Assert.Equal(["x"], function.Params);
        Assert.Null(function.Defaults);
        Assert.Empty(new CalcpadLinter().Lint(staged).Diagnostics);
    }

    [Fact]
    public void DefaultsCanCallKeywordOnlyFunctionsAndPrimedNamesAreEnforced()
    {
        var parser = new MathParser(new MathSettings());
        parser.Parse("base\u2032(*; value) = 2*value");
        parser.Calculate();
        parser.Parse("score(*; x = base\u2032(value = 3)) = x");
        parser.Calculate();
        parser.Parse("score()");
        parser.Calculate();
        Assert.Equal("6", parser.ResultAsVal);
        Assert.Contains("must be passed by name",
            Assert.Throws<MathParserException>(() => parser.Parse("base\u2032(3)")).Message);
    }

    [Theory]
    [InlineData("score(x; *) = x")]
    [InlineData("score(*; x; *; y) = x + y")]
    public void RejectsAnInvalidSeparatorInEngineAndLinter(string source)
    {
        var parser = new ExpressionParser();
        parser.Parse(source);
        Assert.Equal(1, parser.EngineErrorCount);
        Assert.Contains("Use one", parser.HtmlResult);
        var staged = new ContentResolver().GetStagedContent(source);
        Assert.Contains(new CalcpadLinter().Lint(staged).Diagnostics, d => d.Code == "CPD-3216");
    }

    [Fact]
    public void RedefinitionWithoutTheSeparatorRestoresPositionalCalls()
    {
        var parser = new MathParser(new MathSettings());
        parser.Parse("score(x; *; y = 2) = x + y");
        parser.Calculate();
        parser.Parse("score(x; y) = x + y");
        parser.Calculate();
        parser.Parse("score(2; 3)");
        parser.Calculate();
        Assert.Equal("5", parser.ResultAsVal);
    }
}
