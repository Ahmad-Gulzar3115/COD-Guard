namespace CODGuard.Core.Entities;

public class Area
{
    public int Id { get; set; }
    public int CityId { get; set; }
    public string Name { get; set; } = string.Empty;

    public City City { get; set; } = null!;
    public ICollection<RiderArea> RiderAreas { get; set; } = new List<RiderArea>();
    public ICollection<Order> Orders { get; set; } = new List<Order>();
}
