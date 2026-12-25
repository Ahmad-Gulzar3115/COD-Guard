using CODGuard.Core.Constants;
using CODGuard.Core.Models;
using CODGuard.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CODGuard.Services;

/// <summary>R4 queries shared by dispatch and reattempt: which riders cover which areas.</summary>
internal static class RiderCoverage
{
    /// <summary>Riders covering each of the given areas, by area id (one query for all areas).</summary>
    public static async Task<Dictionary<int, IReadOnlyList<StaffOption>>> EligibleRidersByAreaAsync(AppDbContext db, IEnumerable<int> areaIds)
    {
        var ids = areaIds.Distinct().ToList();
        var riders = await (
            from ra in db.RiderAreas.AsNoTracking()
            where ids.Contains(ra.AreaId)
            join ur in db.UserRoles on ra.RiderUserId equals ur.UserId
            join r in db.Roles on ur.RoleId equals r.Id
            where r.Name == Roles.Rider
            orderby ra.Rider.FullName
            select new { ra.AreaId, ra.RiderUserId, ra.Rider.FullName })
            .ToListAsync();

        return riders.GroupBy(r => r.AreaId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<StaffOption>)g.Select(r => new StaffOption(r.RiderUserId, r.FullName)).ToList());
    }

    /// <summary>The rider's name if the user is a Rider; Covers tells whether they cover the area.</summary>
    public static async Task<(string Name, bool Covers)?> CheckRiderAsync(AppDbContext db, string riderId, int areaId)
    {
        var rider = await (
            from u in db.Users
            join ur in db.UserRoles on u.Id equals ur.UserId
            join r in db.Roles on ur.RoleId equals r.Id
            where u.Id == riderId && r.Name == Roles.Rider
            select new { u.FullName, Covers = db.RiderAreas.Any(ra => ra.RiderUserId == u.Id && ra.AreaId == areaId) })
            .FirstOrDefaultAsync();

        return rider is null ? null : (rider.FullName, rider.Covers);
    }
}
