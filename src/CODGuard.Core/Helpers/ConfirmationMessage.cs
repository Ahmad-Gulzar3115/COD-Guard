using System.Globalization;
using System.Text;

namespace CODGuard.Core.Helpers;

public sealed record MessageLine(string ProductName, int Quantity);

/// <summary>
/// Simulated WhatsApp/SMS: builds the confirmation text and a wa.me link that the agent opens or copies
/// manually. Nothing is sent by the system (no paid messaging API).
/// </summary>
public static class ConfirmationMessage
{
    public static string BuildText(
        string shopName,
        string customerName,
        string orderNo,
        IEnumerable<MessageLine> items,
        decimal cashToCollect,
        string address)
    {
        var firstName = customerName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? customerName;
        var itemText = string.Join(", ", items.Select(i => $"{i.ProductName} x{i.Quantity}"));
        var amount = cashToCollect.ToString("N0", CultureInfo.InvariantCulture);

        var sb = new StringBuilder();
        sb.Append("Assalam o Alaikum ").Append(firstName).Append(", this is ").Append(shopName).Append('.').Append('\n');
        sb.Append("Please confirm your order ").Append(orderNo).Append(": ").Append(itemText).Append('.').Append('\n');
        sb.Append("Cash on delivery: Rs ").Append(amount).Append('\n');
        sb.Append("Address: ").Append(address).Append('\n');
        sb.Append("Reply YES to confirm or NO to cancel. Shukriya!");
        return sb.ToString();
    }

    /// <summary>
    /// wa.me needs the number in international form without + or leading zeros: 03001234567 → 923001234567.
    /// Returns null when the phone is not a valid Pakistani mobile number.
    /// </summary>
    public static string? WhatsAppLink(string phone, string text)
    {
        var normalized = PhoneNormalizer.Normalize(phone);
        if (normalized is null)
        {
            return null;
        }

        var international = "92" + normalized[1..];
        return $"https://wa.me/{international}?text={Uri.EscapeDataString(text)}";
    }
}
