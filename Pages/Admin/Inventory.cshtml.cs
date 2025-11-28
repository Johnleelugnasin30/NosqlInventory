using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NoSQlICTinventory.Models;
using NoSQlICTinventory.Services;

namespace NoSQlICTinventory.Pages.Admin;

[Authorize(Policy = "AdminOrEditor")]
public class InventoryModel : PageModel
{
    private readonly ProductService _productService;
    private readonly BorrowingService _borrowingService;

    public InventoryModel(ProductService productService, BorrowingService borrowingService)
    {
        _productService = productService;
        _borrowingService = borrowingService;
    }

    public IReadOnlyList<Product> Products { get; set; } = Array.Empty<Product>();
    public Dictionary<string, bool> ProductHasActiveBorrows { get; set; } = new();
    public IReadOnlyList<string> Categories { get; set; } = Array.Empty<string>();

    [TempData]
    public string? Message { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? CategoryFilter { get; set; }

    public async Task OnGetAsync()
    {
        // Get all categories for the dropdown
        Categories = await _productService.GetAllCategoriesAsync();
        
        var allProducts = await _productService.GetAllAsync();
        
        // Filter by category if provided
        if (!string.IsNullOrWhiteSpace(CategoryFilter))
        {
            Products = allProducts
                .Where(p => p.Category.Equals(CategoryFilter, StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p.Category)
                .ThenBy(p => p.Name)
                .ToList();
        }
        else
        {
            // Sort by category, then by name
            Products = allProducts
                .OrderBy(p => p.Category)
                .ThenBy(p => p.Name)
                .ToList();
        }
        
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

