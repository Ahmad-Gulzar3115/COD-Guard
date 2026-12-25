using CODGuard.Core.Enums;

namespace CODGuard.Core.Models;

/// <summary>What the public dispute page may show: order number and masked phone only.</summary>
public sealed record DisputeView(
    string OrderNo,
    string PhoneMasked,
    DateTime RefusedAt,
    string? RiderReason,
    DateTime ExpiresAt);

public enum DisputeLookup { Open, NotFound, AlreadyAnswered, Expired }

public sealed record DisputeLookupResult(DisputeLookup Status, DisputeView? View);

/// <summary>A parcel refused on its last attempt so far, still within (or past) the reattempt window.</summary>
public sealed record ReattemptAlert(
    int OrderId,
    string OrderNo,
    string CustomerName,
    string AreaName,
    string CityName,
    int AreaId,
    string RiderId,
    string RiderName,
    string? RefusalReason,
    DateTime RefusedAt,
    DateTime Deadline,
    int? DisputeId,
    DisputeResponse? DisputeResponse,
    string? CustomerComment,
    byte[] RowVersion,
    IReadOnlyList<StaffOption> EligibleRiders);

/// <summary>A freshly issued link, shown once to the admin.</summary>
public sealed record IssuedDisputeLink(string OrderNo, string CustomerPhone, string Token, string MessageForCustomer);

public sealed record RiderReliabilityRow(string RiderId, int Refusals, int Denied, double? Reliability);

/// <summary>Dispute details under a Refused attempt on the admin order page.</summary>
public sealed record DisputeInfo(int Id, int DeliveryAttemptNo, DisputeResponse Response, DateTime ExpiresAt, DateTime? RespondedAt, string? CustomerComment);

public sealed record MaintenanceResult(int DisputesExpired, int OrdersReturned);
