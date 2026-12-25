using CODGuard.Core.Entities;

namespace CODGuard.Core.Interfaces;

public interface IAccountService
{
    /// <summary>
    /// Creates a Customer login and its Customer row in one transaction. If the phone already belongs
    /// to a customer without a login (seller-entered order), that row is linked instead.
    /// </summary>
    Task<RegisterResult> RegisterCustomerAsync(string fullName, string email, string phone, string password);

    /// <summary>The role whose dashboard the user should land on after login (Admin > Agent > Rider > Customer).</summary>
    Task<string?> GetLandingRoleAsync(ApplicationUser user);
}

public sealed record RegisterResult(bool Succeeded, ApplicationUser? User, IReadOnlyList<string> Errors)
{
    public static RegisterResult Success(ApplicationUser user) => new(true, user, Array.Empty<string>());
    public static RegisterResult Fail(params string[] errors) => new(false, null, errors);
}
