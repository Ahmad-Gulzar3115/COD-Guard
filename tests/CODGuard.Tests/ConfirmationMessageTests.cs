using CODGuard.Core.Helpers;

namespace CODGuard.Tests;

/// <summary>Simulated WhatsApp message and wa.me link (no messaging API).</summary>
public class ConfirmationMessageTests
{
    private static string SampleText() => ConfirmationMessage.BuildText(
        "CODGuard Demo Store",
        "Zainab Malik",
        "CG-261218-0001",
        new[] { new MessageLine("Lawn Suit", 1), new MessageLine("Analog Wrist Watch", 2) },
        5750m,
        "House 12, Gulberg, Lahore. Landmark: Near Liberty Market");

    [Fact]
    public void Text_contains_first_name_order_items_amount_and_address()
    {
        var text = SampleText();

        Assert.StartsWith("Assalam o Alaikum Zainab, this is CODGuard Demo Store.", text);
        Assert.Contains("CG-261218-0001", text);
        Assert.Contains("Lawn Suit x1, Analog Wrist Watch x2", text);
        Assert.Contains("Rs 5,750", text);
        Assert.Contains("Landmark: Near Liberty Market", text);
        Assert.Contains("Reply YES to confirm or NO to cancel", text);
    }

    [Theory]
    [InlineData("03001234567")]
    [InlineData("+92 300-1234567")]
    [InlineData("0092 300 1234567")]
    public void Link_uses_international_number_without_plus_or_zero(string phone)
    {
        var link = ConfirmationMessage.WhatsAppLink(phone, "Hi");

        Assert.Equal("https://wa.me/923001234567?text=Hi", link);
    }

    [Fact]
    public void Link_encodes_spaces_newlines_and_ampersands()
    {
        var link = ConfirmationMessage.WhatsAppLink("03001234567", "A & B\nRs 1,000")!;
        var query = link.Split("?text=")[1];

        Assert.Equal("A%20%26%20B%0ARs%201%2C000", query);
        Assert.Equal("A & B\nRs 1,000", Uri.UnescapeDataString(query));
    }

    [Fact]
    public void Full_message_round_trips_through_the_link()
    {
        var text = SampleText();
        var link = ConfirmationMessage.WhatsAppLink("03001234567", text)!;

        Assert.DoesNotContain(" ", link);
        Assert.Equal(text, Uri.UnescapeDataString(link.Split("?text=")[1]));
    }

    [Fact]
    public void Invalid_phone_gives_no_link()
    {
        Assert.Null(ConfirmationMessage.WhatsAppLink("12345", "Hi"));
    }
}
