using CODGuard.Core.Constants;
using CODGuard.Core.Entities;
using CODGuard.Core.Helpers;
using CODGuard.Core.Interfaces;
using CODGuard.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CODGuard.Services;

public class AccountService : IAccountService
{
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly ILogger<AccountService> _logger;

    public AccountService(AppDbContext db, UserManager<ApplicationUser> userManager, ILogger<AccountService> logger)
    {
        _db = db;
        _userManager = userManager;
        _logger = logger;
    }

    public async Task<RegisterResult> RegisterCustomerAsync(string fullName, string email, string phone, string password)
    {
        var normalizedPhone = PhoneNormalizer.Normalize(phone);
        if (normalizedPhone is null)
        {
            return RegisterResult.Fail("Enter a valid Pakistani mobile number, e.g. 0300 1234567 or +92 300 1234567.");
        }

        var existingCustomer = await _db.Customers.FirstOrDefaultAsync(c => c.Phone == normalizedPhone);
        if (existingCustomer?.UserId is not null)
        {
            return RegisterResult.Fail("An account with this phone number already exists. Please log in instead.");
        }

        // Create the login and the Customer row together: either both are saved or neither.
        // The execution strategy is required because the DbContext uses EnableRetryOnFailure.
        var strategy = _db.Database.CreateExecutionStrategy();
        try
        {
            return await strategy.ExecuteAsync(async () =>
            {
                await using var tx = await _db.Database.BeginTransactionAsync();

                var user = new ApplicationUser
                {
                    UserName = email.Trim(),
                    Email = email.Trim(),
                    FullName = fullName.Trim(),
                    PhoneNumber = normalizedPhone,
                };

                var created = await _userManager.CreateAsync(user, password);
                if (!created.Succeeded)
                {
                    return RegisterResult.Fail(created.Errors.Select(e => e.Description).ToArray());
                }

                var roleAdded = await _userManager.AddToRoleAsync(user, Roles.Customer);
                if (!roleAdded.Succeeded)
                {
                    return RegisterResult.Fail(roleAdded.Errors.Select(e => e.Description).ToArray());
                }

                if (existingCustomer is not null)
                {
                    // Seller entered a WhatsApp/Instagram order for this phone earlier: link it.
                    existingCustomer.UserId = user.Id;
                    existingCustomer.FullName = user.FullName;
                }
                else
                {
                    _db.Customers.Add(new Customer
                    {
                        UserId = user.Id,
                        FullName = user.FullName,
                        Phone = normalizedPhone,
                    });
                }

                await _db.SaveChangesAsync();
                await tx.CommitAsync();
                return RegisterResult.Success(user);
            });
        }
        catch (DbUpdateException ex)
        {
            // Unique index on Customer.Phone or Customer.UserId hit by a simultaneous registration.
            _logger.LogWarning(ex, "Customer registration failed on a unique constraint for phone {Phone}", PhoneNormalizer.Mask(normalizedPhone));
            return RegisterResult.Fail("This phone number was just registered by another account. Please log in or use a different number.");
        }
    }

    public async Task<string?> GetLandingRoleAsync(ApplicationUser user)
    {
        var roles = await _userManager.GetRolesAsync(user);
        return Roles.All.FirstOrDefault(roles.Contains);
    }
}
