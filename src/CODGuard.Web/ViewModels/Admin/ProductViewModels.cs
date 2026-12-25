using System.ComponentModel.DataAnnotations;

namespace CODGuard.Web.ViewModels.Admin;

public class ProductListItemViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public int Stock { get; set; }
    public bool IsActive { get; set; }
    public bool HasOrders { get; set; }
}

public class ProductFormViewModel
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Enter the product name.")]
    [StringLength(120, MinimumLength = 2, ErrorMessage = "Name must be 2 to 120 characters.")]
    [Display(Name = "Product name")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter a SKU.")]
    [RegularExpression("^[A-Za-z0-9-]{2,40}$", ErrorMessage = "SKU may use letters, digits and dashes (2 to 40 characters).")]
    [Display(Name = "SKU")]
    public string Sku { get; set; } = string.Empty;

    [Required(ErrorMessage = "Enter the price.")]
    [Range(typeof(decimal), "1", "10000000", ErrorMessage = "Price must be between Rs 1 and Rs 10,000,000.")]
    [Display(Name = "Price (Rs)")]
    public decimal? Price { get; set; }

    [Required(ErrorMessage = "Enter the stock quantity.")]
    [Range(0, 100000, ErrorMessage = "Stock must be between 0 and 100,000.")]
    [Display(Name = "Stock")]
    public int? Stock { get; set; }

    [Display(Name = "Active (shown in the customer catalog)")]
    public bool IsActive { get; set; } = true;
}
