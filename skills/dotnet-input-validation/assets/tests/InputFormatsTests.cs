namespace MyApp.Validation.Tests;

public sealed class InputFormatsTests
{
    [Theory]
    [InlineData("user@example.com")]
    [InlineData("first.last+tag@sub.example.org")]
    [InlineData("user@b\u00FCcher.example")]
    [InlineData("user@B\u00DCCHER.example")]
    [InlineData("user@xn--bcher-kva.example")]
    public void IsEmail_PracticalAddress_ReturnsTrue(string value)
    {
        Assert.True(InputFormats.IsEmail(value));
    }

    [Theory]
    [InlineData("Name <user@example.com>")]
    [InlineData("first last@example.com")]
    [InlineData("user@localhost")]
    [InlineData("user@@example.com")]
    [InlineData(".user@example.com")]
    [InlineData("user..name@example.com")]
    [InlineData("user@-example.com")]
    [InlineData("user@example.com\n")]
    [InlineData("user@example.com\u200B")]
    [InlineData("user@exa\u00ADmple.com")]
    [InlineData("user@\uFF45xample.com")]
    [InlineData("user@example\u3002com")]
    [InlineData("user@192.168.0.1")]
    [InlineData("user@example.123")]
    [InlineData("")]
    [InlineData(null)]
    public void IsEmail_InvalidOrDisguisedAddress_ReturnsFalse(string? value)
    {
        Assert.False(InputFormats.IsEmail(value));
    }

    [Fact]
    public void IsEmail_LocalPartLongerThan64_ReturnsFalse()
    {
        string value = new string('a', 65) + "@example.com";

        Assert.False(InputFormats.IsEmail(value));
    }

    [Theory]
    [InlineData("+14155550123", true)]
    [InlineData("+442071838750", true)]
    [InlineData("+1234567", true)]
    [InlineData("+123456", false)]
    [InlineData("+1234567890123456", false)]
    [InlineData("+04155550123", false)]
    [InlineData("14155550123", false)]
    [InlineData("+1 415 555 0123", false)]
    public void IsE164PhoneNumber_Value_ReturnsExpected(string value, bool expected)
    {
        Assert.Equal(expected, InputFormats.IsE164PhoneNumber(value));
    }

    [Theory]
    [InlineData("EUR", true)]
    [InlineData("eur", false)]
    [InlineData("EURO", false)]
    [InlineData("E1R", false)]
    public void IsCurrencyCode_Value_ReturnsExpected(string value, bool expected)
    {
        Assert.Equal(expected, InputFormats.IsCurrencyCode(value));
    }

    [Theory]
    [InlineData("GB82WEST12345698765432", true)]
    [InlineData("DE89370400440532013000", true)]
    [InlineData("GB82WEST12345698765433", false)]
    [InlineData("GB82 WEST 1234 5698 7654 32", false)]
    [InlineData("gb82west12345698765432", false)]
    [InlineData("GB82", false)]
    [InlineData("DE98370400440000000042", true)]
    [InlineData("DE01370400440000000042", false)]
    public void IsIban_Value_ReturnsExpected(string value, bool expected)
    {
        Assert.Equal(expected, InputFormats.IsIban(value));
    }

    [Theory]
    [InlineData("https://example.com/path?query=1", true)]
    [InlineData("http://example.com", false)]
    [InlineData("https://user:secret@example.com", false)]
    [InlineData("/relative/path", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("https://example.com\n", false)]
    [InlineData(" https://example.com", false)]
    [InlineData("https://example.com/a b", false)]
    [InlineData("https://exa\u200Bmple.com", false)]
    [InlineData("https://example.com\u3002evil.com", false)]
    [InlineData("https://192.168.0.1/admin", false)]
    [InlineData("https://localhost/", false)]
    [InlineData("https://b\u00FCcher.example/path", true)]
    public void IsHttpsUrl_Value_ReturnsExpected(string value, bool expected)
    {
        Assert.Equal(expected, InputFormats.IsHttpsUrl(value));
    }
}
