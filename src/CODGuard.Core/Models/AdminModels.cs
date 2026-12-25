namespace CODGuard.Core.Models;

// Read models returned by the admin services. Controllers map them to ViewModels;
// views never receive entities.

public sealed record CityWithAreas(int Id, string Name, IReadOnlyList<AreaRow> Areas);

public sealed record AreaRow(int Id, int CityId, string CityName, string Name, int OrderCount, IReadOnlyList<string> RiderNames);

/// <summary>An area for dropdowns, labelled with its city.</summary>
public sealed record AreaOption(int Id, string Name, string CityName);

public sealed record ProductRow(int Id, string Name, string Sku, decimal Price, int Stock, bool IsActive, bool HasOrders);

public sealed record ProductInput(string Name, string Sku, decimal Price, int Stock, bool IsActive);

public sealed record StaffRow(
    string Id,
    string FullName,
    string Email,
    string? Phone,
    string Role,
    bool IsLockedOut,
    IReadOnlyList<AreaOption> Areas);

public sealed record StaffInput(string FullName, string Email, string? Phone, string Role, string Password);
