using CODGuard.Core.Helpers;

namespace CODGuard.Tests;

public class PhoneNormalizerTests
{
    [Theory]
    [InlineData("03001234567")]
    [InlineData("0300 1234567")]
    [InlineData("0300-1234567")]
    [InlineData("+92 300-1234567")]
    [InlineData("+923001234567")]
    [InlineData("923001234567")]
    [InlineData("0092 300 1234567")]
    [InlineData("00923001234567")]
    [InlineData("3001234567")]
    [InlineData(" (0300) 123-4567 ")]
    public void Normalize_AcceptedFormats_Return03Format(string input)
    {
        Assert.Equal("03001234567", PhoneNormalizer.Normalize(input));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("0300123456")]       // too short
    [InlineData("030012345678")]     // too long
    [InlineData("04235761234")]      // landline, not mobile
    [InlineData("+1 300 1234567")]   // other country
    [InlineData("0300-12345ab")]     // letters
    public void Normalize_InvalidInput_ReturnsNull(string? input)
    {
        Assert.Null(PhoneNormalizer.Normalize(input));
    }

    [Fact]
    public void Mask_ShowsOnlyLastFourDigits()
    {
        Assert.Equal("03XX-XXX4567", PhoneNormalizer.Mask("03001234567"));
    }
}
