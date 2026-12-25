namespace CODGuard.Core.Entities;

public class City
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;

    public ICollection<Area> Areas { get; set; } = new List<Area>();
}
