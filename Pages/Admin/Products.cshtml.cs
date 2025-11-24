using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NoSQlICTinventory.Models;
using NoSQlICTinventory.Services;

namespace NoSQlICTinventory.Pages.Admin;

[Authorize(Policy = "AdminOrEditor")]
public class ProductsModel : PageModel
{
    private readonly ProductService _productService;

    public ProductsModel(ProductService productService)
    {
        _productService = productService;
    }

    public IReadOnlyList<Product> Products { get; set; } = Array.Empty<Product>();

    [TempData]
    public string? Message { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync()
    {
        Products = await _productService.GetAllAsync();
    }

    public async Task<IActionResult> OnPostDeleteAsync(string id)
    {
        // Only admin can delete products
        var userRole = User.FindFirst("role")?.Value ?? "";
        if (!string.Equals(userRole, "admin", StringComparison.OrdinalIgnoreCase))
        {
            ErrorMessage = "Only administrators can delete products.";
            return RedirectToPage();
        }

        if (string.IsNullOrEmpty(id))
        {
            ErrorMessage = "Product ID is required.";
            return RedirectToPage();
        }

        try
        {
            await _productService.DeleteAsync(id);
            Message = "Product deleted successfully.";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Error deleting product: {ex.Message}";
        }

        return RedirectToPage();
    }
}

