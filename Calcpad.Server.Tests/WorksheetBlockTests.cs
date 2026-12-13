using Calcpad.Core;
using Calcpad.Highlighter.ContentResolution;
using Calcpad.Highlighter.Linter;
using Calcpad.Server.Services;
using Xunit;

namespace Calcpad.Server.Tests;

public class WorksheetBlockTests
{
    private const string Module = """
        demo(f′_c; factor = 2) = $block{
            'Concrete strength {; | : and ''quote''},'f′_c;
            #hide;
            'Hidden intermediate,'tmp = f′_c * factor;
            #show
            'Result,'tmp + max(1; 0);
            'Definition only: $(not a call)'
        }
        'Caller still visible'
        demo(10)
        """;

    [Theory]
    [InlineData("demo(10)")]
    [InlineData("demo(f\u2032_c = 10)")]
    public async Task PreviewRendersTheDefinitionAndDoesNotTraceTheCall(string call)
    {
        var service = new CalcpadService();
        var html = await service.ConvertAsync(Module.Replace("demo(10)", call));

        Assert.DoesNotContain("class=\"err\"", html);
        Assert.Contains("Concrete strength", html);
        Assert.Contains("Definition only: $(not a call)", html);
        Assert.Contains("Caller still visible", html);
        Assert.Contains(" = 21</span>", html);
        Assert.DoesNotContain("Hidden intermediate", html);
        Assert.Equal(1, html.Split("Concrete strength").Length - 1);
    }

    [Fact]
    public async Task BatchPublishUsesTheSameStaticBlockRendering()
    {
        var request = new PublishBatchRequest
        {
            ForPrint = true,
            Items = [new PublishBatchItem { Id = "module", Content = Module }]
        };
        string? publishedHtml = null;
        var result = await new CalcpadService().PublishBatchAsync(request, CancellationToken.None, (html, _, _) =>
        {
            publishedHtml = html;
            return Task.FromResult("%PDF"u8.ToArray());
        });

        Assert.Null(Assert.Single(result.Results).Error);
        Assert.NotNull(publishedHtml);
        Assert.Contains("Concrete strength", publishedHtml);
        Assert.DoesNotContain("Hidden intermediate", publishedHtml);
    }

    [Fact]
    public void BlockRendersValidWordMathWithEscapedCommentText()
    {
        const string source = """
            demo(x) = $block{
                'Text & <tag>,'x + 1;
            }
            """;
        var parser = new ExpressionParser();
        parser.Settings.Math.FormatEquations = true;
        parser.Parse(source);

        Assert.Equal(0, parser.EngineErrorCount);
        Assert.Contains("Text &amp; &lt;tag&gt;", parser.HtmlResult);
        var xml = Assert.Single(parser.OpenXmlExpressions);
        Assert.Contains("Text &amp; &lt;tag&gt;", xml);
        System.Xml.Linq.XElement.Parse($"""<root xmlns:m="http://schemas.openxmlformats.org/officeDocument/2006/math" xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">{xml}</root>""");
    }

    [Fact]
    public void LinterUnderstandsBlockLabelsAndScopedVisibility()
    {
        var staged = new ContentResolver().GetStagedContent(Module);
        var result = new CalcpadLinter().Lint(staged);

        Assert.Empty(result.Diagnostics);
        var function = Assert.Single(staged.Stage3.FunctionsWithParams, f => f.Name == "demo");
        Assert.Equal(["f′_c", "factor"], function.Params);
        Assert.Contains(function.CommandBlock.Statements, s => s.StartsWith("tmp = "));
    }

    [Fact]
    public async Task UnsupportedIncludeIsNotFetchedAndReportsItsSourceLine()
    {
        const string source = """
            sample(x) = $block{
                #include https://example.invalid/calculation.cpd
                x;
            }
            """;
        var fetches = 0;
        await IncludeResolver.ResolveRemoteIncludesAsync(source, _ =>
        {
            ++fetches;
            return Task.FromResult("");
        });
        Assert.Equal(0, fetches);

        var parser = new ExpressionParser();
        parser.Parse(source);
        Assert.Equal(1, parser.EngineErrorCount);
        Assert.Contains("data-text=\"2\"", parser.HtmlResult);
        Assert.Contains("not supported inside $block", parser.HtmlResult);

        var result = new CalcpadLinter().Lint(new ContentResolver().GetStagedContent(source));
        var diagnostic = Assert.Single(result.Diagnostics, d => d.Code == "CPD-3409");
        Assert.Equal(1, diagnostic.Line);
    }

    [Fact]
    public void NestedBlockAndExplicitContinuationKeepTheirOwnRows()
    {
        const string source = """
            demo(x) = _
            $block {
                #hide
                tmp = $block{
                    'Nested { note'
                    x * _
                        2;
                };
                #show;
                'Outer result,'tmp + 1;
            }
            demo(3)
            """;
        var parser = new ExpressionParser();
        parser.Parse(source);
        Assert.Equal(0, parser.EngineErrorCount);
        Assert.Contains(" = 7</span>", parser.HtmlResult);
        Assert.Contains("Outer result", parser.HtmlResult);
        Assert.DoesNotContain("Nested { note", parser.HtmlResult);
    }

    [Theory]
    [InlineData("$block")]
    [InlineData("$inline")]
    public void ExistingMathOnlyFunctionsStillCalculate(string command)
    {
        var parser = new MathParser(new MathSettings());
        parser.Parse("demo(x) = " + command + "{y = x * 2; y + 1}");
        parser.Calculate();
        parser.Parse("demo(10)");
        parser.Calculate();
        Assert.Equal("21", parser.ResultAsVal);
    }
}
