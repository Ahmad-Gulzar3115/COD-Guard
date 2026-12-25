using CODGuard.Core.Common;
using CODGuard.Core.Models;

namespace CODGuard.Core.Interfaces;

public interface IProductService
{
    Task<IReadOnlyList<ProductRow>> GetAllAsync();
    Task<ProductRow?> GetAsync(int id);
    Task<ServiceResult> CreateAsync(ProductInput input);
    Task<ServiceResult> UpdateAsync(int id, ProductInput input);
    /// <summary>Blocked if the product appears on any order (deactivate it instead).</summary>
    Task<ServiceResult> DeleteAsync(int id);
    Task<ServiceResult<bool>> ToggleActiveAsync(int id);
    /// <summary>Active products for the customer catalog and the admin order form.</summary>
    Task<IReadOnlyList<CatalogProduct>> GetCatalogAsync();
}
