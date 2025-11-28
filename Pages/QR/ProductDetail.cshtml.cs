using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NoSQlICTinventory.Models;
using NoSQlICTinventory.Services;

namespace NoSQlICTinventory.Pages.QR;

public class ProductDetailModel : PageModel
{
    private readonly ProductService _productService;
    private readonly BorrowingService _borrowingService;

    public ProductDetailModel(ProductService productService, BorrowingService borrowingService)
    {
        _productService = productService;
        _borrowingService = borrowingService;
    }

    public Product? Product { get; set; }
    public bool HasActiveBorrows { get; set; }
    public string AvailabilityStatus { get; set; } = "Unknown";
    public string StatusBadgeClass { get; set; } = "badge-secondary";
    public string StatusIcon { get; set; } = "fa-question-circle";

    public async Task<IActionResult> OnGetAsync(string? id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return NotFound();
        }

        Product = await _productService.GetAsync(id);
        
        if (Product == null)
        {
            return NotFound();
        }

        // Check for active borrows (approved but not returned)
        var allBorrows = await _borrowingService.GetAllAsync();
        HasActiveBorrows = allBorrows.Any(b => b.ProductId == Product.Id && 
                                               b.Status == "approved" && 
                                               b.ReturnDate == null);

        // Determine availability status
        if (Product.Status == "broken")
        {
            AvailabilityStatus = "Under Maintenance";
            StatusBadgeClass = "badge-warning";
            StatusIcon = "fa-tools";
        }
        else if (HasActiveBorrows || Product.Status == "borrowed")
        {
            AvailabilityStatus = "Not Available (Currently Borrowed)";
            StatusBadgeClass = "badge-danger";
            StatusIcon = "fa-hand-holding";
        }
        else if (Product.Status == "available" && Product.Quantity > 0)
        {
            AvailabilityStatus = $"Available ({Product.Quantity} in stock)";
            StatusBadgeClass = "badge-success";
            StatusIcon = "fa-check-circle";
        }
        else if (Product.Quantity == 0)
        {
            AvailabilityStatus = "Out of Stock";
            StatusBadgeClass = "badge-danger";
            StatusIcon = "fa-times-circle";
        }
        else
        {
            AvailabilityStatus = "Available";
            StatusBadgeClass = "badge-success";
            StatusIcon = "fa-check-circle";
        }

        return Page();
    }
}

