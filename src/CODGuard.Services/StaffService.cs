using CODGuard.Core.Common;
using CODGuard.Core.Constants;
using CODGuard.Core.Entities;
using CODGuard.Core.Helpers;
using CODGuard.Core.Interfaces;
using CODGuard.Core.Models;
using CODGuard.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CODGuard.Services;

public class StaffService : IStaffService
{
    private static readonly string[] StaffRoles = { Roles.Agent, Roles.Rider };

    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ILogger<StaffService> _logger;

    public StaffService(AppDbContext db, UserManager<ApplicationUser> userManager, ILogger<StaffService> logger)
    {
        _db = db;
        _userManager = userManager;
        _logger = logger;
    }

    public async Task<IReadOnlyList<StaffRow>> GetStaffAsync()
    {
        // Users with the Agent or Rider role, with their role name (one query via the Identity tables).
        var staff = await (
            from u in _db.Users.AsNoTracking()
            join ur in _db.UserRoles on u.Id equals ur.UserId
            join r in _db.Roles on ur.RoleId equals r.Id
            where r.Name == Roles.Agent || r.Name == Roles.Rider
            orderby r.Name, u.FullName
            select new { u.Id, u.FullName, u.Email, u.PhoneNumber, Role = r.Name!, u.LockoutEnd })
            .ToListAsync();

        var ids = staff.Select(s => s.Id).ToList();
        var areas = await _db.RiderAreas.AsNoTracking()
            .Where(ra => ids.Contains(ra.RiderUserId))
            .OrderBy(ra => ra.Area.City.Name).ThenBy(ra => ra.Area.Name)
            .Select(ra => new { ra.RiderUserId, Option = new AreaOption(ra.AreaId, ra.Area.Name, ra.Area.City.Name) })
            .ToListAsync();

        var now = DateTimeOffset.UtcNow;
        return staff.Select(s => new StaffRow(
                s.Id, s.FullName, s.Email ?? string.Empty, s.PhoneNumber, s.Role,
                s.LockoutEnd.HasValue && s.LockoutEnd > now,
                areas.Where(a => a.RiderUserId == s.Id).Select(a => a.Option).ToList()))
            .ToList();
    }

    public async Task<StaffRow?> GetRiderAsync(string riderId)
    {
        var all = await GetStaffAsync();
        return all.FirstOrDefault(s => s.Id == riderId && s.Role == Roles.Rider);
    }

    public async Task<IReadOnlyList<StaffOption>> GetAgentOptionsAsync() =>
        await (
            from u in _db.Users.AsNoTracking()
            join ur in _db.UserRoles on u.Id equals ur.UserId
            join r in _db.Roles on ur.RoleId equals r.Id
            where r.Name == Roles.Agent
            orderby u.FullName
            select new StaffOption(u.Id, u.FullName))
            .ToListAsync();

    public async Task<ServiceResult> CreateStaffAsync(StaffInput input)
    {
        if (!StaffRoles.Contains(input.Role))
        {
            return ServiceResult.Fail("Staff role must be Agent or Rider.");
        }

        string? phone = null;
        if (!string.IsNullOrWhiteSpace(input.Phone))
        {
            phone = PhoneNormalizer.Normalize(input.Phone);
            if (phone is null)
            {
                return ServiceResult.Fail("Enter a valid Pakistani mobile number, e.g. 0300 1234567.");
            }
        }

        var email = input.Email.Trim();
        if (await _userManager.FindByEmailAsync(email) is not null)
        {
            return ServiceResult.Fail($"An account with the email {email} already exists.");
        }

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = input.FullName.Trim(),
            PhoneNumber = phone,
        };

        // Login and role are saved together, so a failed role assignment leaves no half-created user.
        var strategy = _db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await _db.Database.BeginTransactionAsync();

            var created = await _userManager.CreateAsync(user, input.Password);
            if (!created.Succeeded)
            {
                return ServiceResult.Fail(string.Join(" ", created.Errors.Select(e => e.Description)));
            }

            var role = await _userManager.AddToRoleAsync(user, input.Role);
            if (!role.Succeeded)
            {
                return ServiceResult.Fail(string.Join(" ", role.Errors.Select(e => e.Description)));
            }

            await tx.CommitAsync();
            _logger.LogInformation("Staff account {Email} created as {Role}", email, input.Role);
            return ServiceResult.Ok();
        });
    }

    public async Task<ServiceResult> AddRiderAreaAsync(string riderId, int areaId)
    {
        var rider = await _userManager.FindByIdAsync(riderId);
        if (rider is null || !await _userManager.IsInRoleAsync(rider, Roles.Rider))
        {
            return ServiceResult.Fail("Rider not found.");
        }

        var area = await _db.Areas.AsNoTracking()
            .Where(a => a.Id == areaId)
            .Select(a => new { a.Name, City = a.City.Name })
            .FirstOrDefaultAsync();
        if (area is null)
        {
            return ServiceResult.Fail("Area not found.");
        }

        var duplicateMessage = $"{rider.FullName} already covers {area.Name}, {area.City}.";
        if (await _db.RiderAreas.AnyAsync(ra => ra.RiderUserId == riderId && ra.AreaId == areaId))
        {
            return ServiceResult.Fail(duplicateMessage);
        }

        _db.RiderAreas.Add(new RiderArea { RiderUserId = riderId, AreaId = areaId });
        try
        {
            await _db.SaveChangesAsync();
            return ServiceResult.Ok();
        }
        catch (DbUpdateException ex)
        {
            // Composite primary key (RiderUserId, AreaId) caught a simultaneous duplicate.
            _logger.LogWarning(ex, "Duplicate rider area {RiderId}/{AreaId}", riderId, areaId);
            return ServiceResult.Fail(duplicateMessage);
        }
    }

    public async Task<ServiceResult> RemoveRiderAreaAsync(string riderId, int areaId)
    {
        var link = await _db.RiderAreas.FindAsync(riderId, areaId);
        if (link is null)
        {
            return ServiceResult.Fail("This rider does not cover that area.");
        }

        _db.RiderAreas.Remove(link);
        await _db.SaveChangesAsync();
        return ServiceResult.Ok();
    }
}
