using Calcpad.Core;
using Calcpad.Highlighter.ContentResolution;
using Calcpad.Highlighter.Linter;
using Calcpad.Highlighter.Tokenizer;
using Calcpad.Highlighter.Tokenizer.Models;

namespace Calcpad.Tests;

public class MacroTrailingCommentTests
{
    private const string Source = "#def check$(name$; x$)\n'a'\nx$ = 2\n#end def\ncheck$('test'; 3) '[AISC G2-1]'\n";

    [Fact]
    public void MacroOutputRetainsTrailingCommentOnLastLine()
    {
        var parser = new MacroParser();
        Assert.False(parser.Parse(Source, out var expanded, null, 0, false));
        Assert.Contains("3 = 2 '[AISC G2-1]'", expanded);
    }

    [Fact]
    public void EditorAcceptsTrailingComment()
    {
        var staged = new ContentResolver().GetStagedContent(Source);
        Assert.Contains(staged.Stage3.Lines, line => line.Contains("3 = 2 '[AISC G2-1]'"));
        var result = new CalcpadLinter().Lint(staged);
        Assert.DoesNotContain(result.Diagnostics, d => d.Line == 4);
    }

    [Theory]
    [InlineData(3, "PASS")]
    [InlineData(0, "FAIL")]
    public void ConditionalMacroCommentAppearsInRenderedOutput(int value, string expected)
    {
        var source = $"#def check$(name$; x$)\n#if x$ > 1\n'PASS'\n#else\n'FAIL'\n#end if\n#end def\ncheck$('test'; {value}) '[AISC G2-1]'\n";
        var macro = new MacroParser();
        Assert.False(macro.Parse(source, out var expanded, null, 0, false));
        var parser = new ExpressionParser();
        parser.Parse(expanded, true, false);
        var staged = new ContentResolver().GetStagedContent(source);
        var result = new CalcpadLinter().Lint(staged);
        Assert.DoesNotContain(result.Diagnostics, d => d.Line == 7);
        Assert.Contains($"{expected}  [AISC G2-1] </p>", parser.HtmlResult);
    }

    [Fact]
    public void EditorHighlightsTheTrailingCommentAfterTheMacroArguments()
    {
        const string source = "check$('Stiffener plate thickness ratio'; b_cp/t_cp; 0.56*sqrt(E_s/F_yp)) '[AISC A360 eq. G2-1]";
        var tokens = new CalcpadTokenizer().Tokenize(source).Tokens;
        Assert.Contains(tokens, token => token.Type == TokenType.Comment && token.Text.Contains("AISC A360"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("' [AISC A360 eq. G2-12]")]
    [InlineData(" '[AISC A360 eq. G2-1]")]
    public void LintsRealisticMacroWithOrWithoutTrailingComment(string suffix)
    {
        var source = "#def limit_check$(name$; value$; limit$)\n" +
            "#if value$ < limit$\n'name$' <span class=\"ok\">OK</span>\n#else\n'name$' <span class=\"err\">NG</span>\n#end if\n#end def\n" +
            "b_cp = 2\nt_cp = 1\nE_s = 29000\nF_yp = 50\n" +
            "limit_check$('Stiffener plate thickness ratio'; b_cp/t_cp; 0.56*sqrt(E_s/F_yp))" + suffix;
        var result = new CalcpadLinter().Lint(new ContentResolver().GetStagedContent(source));
        Assert.True(result.Diagnostics.Count == 0, string.Join("\n", result.Diagnostics.Select(d => $"{d.Line} {d.Code} {d.Message}")));
    }
}
