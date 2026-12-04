namespace MyApp.Validation.Tests;

public sealed class TextRulesTests
{
    [Fact]
    public void NormalizeText_DecomposedAccent_ReturnsComposedTrimmedText()
    {
        string decomposed = "  Cafe\u0301 ";

        string? normalized = TextRules.NormalizeText(decomposed);

        Assert.Equal("Caf\u00E9", normalized);
    }

    [Fact]
    public void NormalizeIdentifier_FullWidthUpperCase_ReturnsAsciiLowerCase()
    {
        string identifier = "\uFF21\uFF24\uFF2D\uFF29\uFF2E";

        Assert.Equal("admin", TextRules.NormalizeIdentifier(identifier));
    }

    [Theory]
    [InlineData("plain text", false)]
    [InlineData("line\nbreak", true)]
    [InlineData("tab\tcharacter", true)]
    [InlineData("null\0character", true)]
    [InlineData("report\u202Etxt.exe", true)]
    [InlineData("emoji \U0001F600 and accents \u00E9", false)]
    [InlineData("family emoji \U0001F468\u200D\U0001F469 with a joiner", false)]
    [InlineData("mixed direction \u200F text with a mark", false)]
    [InlineData("line\u2028separator", true)]
    [InlineData("zero\u200Bwidth space", true)]
    [InlineData("byte order\uFEFFmark", true)]
    [InlineData("soft\u00ADhyphen", true)]
    [InlineData("hidden \U000E0041\U000E0042 tag characters", true)]
    [InlineData("\u3164", true)]
    [InlineData("combining\u034Fjoiner", true)]
    [InlineData("nonchar\uFFFF", true)]
    [InlineData("heart \u2764\uFE0F with a variation selector", false)]
    public void HasUnsafeCharacters_SingleLine_ReturnsExpected(string value, bool expected)
    {
        Assert.Equal(expected, TextRules.HasUnsafeCharacters(value));
    }

    [Fact]
    public void HasUnsafeCharacters_MultiLineWithLineBreaks_ReturnsFalse()
    {
        Assert.False(TextRules.HasUnsafeCharacters("first line\r\nsecond\tline", allowLineBreaks: true));
    }

    [Fact]
    public void HasUnsafeCharacters_LoneSurrogate_ReturnsTrue()
    {
        string value = "broken \uD83D text";

        Assert.True(TextRules.HasUnsafeCharacters(value));
        Assert.False(TextRules.IsWellFormedUtf16(value));
    }
}
