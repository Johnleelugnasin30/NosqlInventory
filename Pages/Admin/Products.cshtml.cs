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
    private readonly BorrowingService _borrowingService;

    public ProductsModel(ProductService productService, BorrowingService borrowingService)
    {
        _productService = productService;
        _borrowingService = borrowingService;
    }

    public IReadOnlyList<Product> Products { get; set; } = Array.Empty<Product>();
    public Dictionary<string, bool> ProductHasActiveBorrows { get; set; } = new();

    [TempData]
    public string? Message { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync()
    {
        Products = await _productService.GetAllAsync();
        
        // Check for active borrows (approved but not returned) for each product
        var allBorrows = await _borrowingService.GetAllAsync();
        ProductHasActiveBorrows = Products.ToDictionary(
            p => p.Id,
            p => allBorrows.Any(b => b.ProductId == p.Id && 
                                     b.Status == "approved" && 
                                     b.ReturnDate == null)
        );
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
            var userEmail = User.Identity?.Name ?? "admin";
            await _productService.DeleteAsync(id, userEmail);
            Message = "Product moved to recycle bin successfully.";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Error deleting product: {ex.Message}";
        }

        return RedirectToPage();
    }
}

