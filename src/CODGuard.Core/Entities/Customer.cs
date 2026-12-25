namespace CODGuard.Core.Entities;

/// <summary>
/// A buyer, identified by normalized phone (03XXXXXXXXX). UserId is null when the seller
/// entered a WhatsApp/Instagram order for someone without a login.
/// </summary>
public class Customer
{
    public int Id { get; set; }
    public string? UserId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;

    public ApplicationUser? User { get; set; }
    public ICollection<Order> Orders { get; set; } = new List<Order>();
}
