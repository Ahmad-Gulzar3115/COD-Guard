using CODGuard.Core.Common;
using CODGuard.Core.Entities;
using CODGuard.Core.Interfaces;
using CODGuard.Core.Models;
using CODGuard.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CODGuard.Services;

public class ProductService : IProductService
{
    private readonly AppDbContext _db;
    private readonly ILogger<ProductService> _logger;

    public ProductService(AppDbContext db, ILogger<ProductService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<IReadOnlyList<ProductRow>> GetAllAsync() =>
        await ToRows(_db.Products.OrderBy(p => p.Name)).ToListAsync();

    public Task<ProductRow?> GetAsync(int id) =>
        ToRows(_db.Products.Where(p => p.Id == id)).FirstOrDefaultAsync();

    public async Task<IReadOnlyList<CatalogProduct>> GetCatalogAsync() =>
        await _db.Products.AsNoTracking()
            .Where(p => p.IsActive)
            .OrderBy(p => p.Name)
            .Select(p => new CatalogProduct(p.Id, p.Name, p.Sku, p.Price, p.Stock))
            .ToListAsync();

    public async Task<ServiceResult> CreateAsync(ProductInput input)
    {
        var sku = NormalizeSku(input.Sku);
        if (await _db.Products.AnyAsync(p => p.Sku == sku))
        {
            return ServiceResult.Fail($"SKU \"{sku}\" is already used by another product.");
        }

        _db.Products.Add(new Product
        {
            Name = input.Name.Trim(),
            Sku = sku,
            Price = input.Price,
            Stock = input.Stock,
            IsActive = input.IsActive,
        });
        return await SaveAsync($"SKU \"{sku}\" is already used by another product.");
    }

    public async Task<ServiceResult> UpdateAsync(int id, ProductInput input)
    {
        var product = await _db.Products.FindAsync(id);
        if (product is null)
        {
            return ServiceResult.Fail("Product not found.");
        }

        var sku = NormalizeSku(input.Sku);
        if (await _db.Products.AnyAsync(p => p.Sku == sku && p.Id != id))
        {
            return ServiceResult.Fail($"SKU \"{sku}\" is already used by another product.");
        }

        product.Name = input.Name.Trim();
        product.Sku = sku;
        product.Price = input.Price;
        product.Stock = input.Stock;
        product.IsActive = input.IsActive;
        return await SaveAsync($"SKU \"{sku}\" is already used by another product.");
    }

    public async Task<ServiceResult> DeleteAsync(int id)
    {
        var product = await _db.Products.FindAsync(id);
        if (product is null)
        {
            return ServiceResult.Fail("Product not found.");
        }

        if (await _db.OrderItems.AnyAsync(i => i.ProductId == id))
        {
            return ServiceResult.Fail($"\"{product.Name}\" is on existing orders and cannot be deleted. Deactivate it instead to hide it from the catalog.");
        }

        _db.Products.Remove(product);
        return await SaveAsync($"\"{product.Name}\" is still in use and cannot be deleted.");
    }

    public async Task<ServiceResult<bool>> ToggleActiveAsync(int id)
    {
        var product = await _db.Products.FindAsync(id);
        if (product is null)
        {
            return ServiceResult<bool>.Fail("Product not found.");
        }

        product.IsActive = !product.IsActive;
        await _db.SaveChangesAsync();
        return ServiceResult<bool>.Ok(product.IsActive);
    }

    /// <summary>Projects to ProductRow. Filter and sort the source first (see LocationService.ToAreaRows).</summary>
    private static IQueryable<ProductRow> ToRows(IQueryable<Product> source) =>
        source.AsNoTracking()
            .Select(p => new ProductRow(p.Id, p.Name, p.Sku, p.Price, p.Stock, p.IsActive, p.OrderItems.Any()));

    private static string NormalizeSku(string sku) => sku.Trim().ToUpperInvariant();

    private async Task<ServiceResult> SaveAsync(string conflictMessage)
    {
        try
        {
            await _db.SaveChangesAsync();
            return ServiceResult.Ok();
        }
        catch (DbUpdateException ex)
        {
            _logger.LogWarning(ex, "Product save failed");
            return ServiceResult.Fail(conflictMessage);
        }
    }
}
