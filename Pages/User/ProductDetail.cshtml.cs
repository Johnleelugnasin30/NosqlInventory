using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NoSQlICTinventory.Models;
using NoSQlICTinventory.Services;

namespace NoSQlICTinventory.Pages.User;

[Authorize(Policy = "ApprovedUser")]
public class ProductDetailModel : PageModel
{
    private readonly ProductService _productService;
    private readonly BorrowingService _borrowingService;
    private readonly UserService _userService;

    public ProductDetailModel(ProductService productService, BorrowingService borrowingService, UserService userService)
    {
        _productService = productService;
        _borrowingService = borrowingService;
        _userService = userService;
    }

    public Product? Product { get; set; }
    public IReadOnlyList<BorrowRequest> MyRequests { get; set; } = Array.Empty<BorrowRequest>();

    [TempData]
    public string? Message { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    [BindProperty]
    public string? BorrowReason { get; set; }

    public async Task<IActionResult> OnGetAsync(string? id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return RedirectToPage("/User/Products");
        }

        Product = await _productService.GetAsync(id);
        
        if (Product == null)
        {
            return Page();
        }

        // Get user's borrowing requests for this product
        var userEmail = User.FindFirstValue(ClaimTypes.Email);
        if (!string.IsNullOrEmpty(userEmail))
        {
            var user = await _userService.GetByEmailAsync(userEmail);
            if (user != null)
            {
                var allRequests = await _borrowingService.GetByUserIdAsync(user.Id);
                MyRequests = allRequests.Where(r => r.ProductId == id).ToList();
            }
        }

        return Page();
    }

    public async Task<IActionResult> OnPostBorrowAsync(string productId)
    {
        if (string.IsNullOrEmpty(productId))
        {
            ErrorMessage = "Product ID is required.";
            return RedirectToPage(new { id = productId });
        }

        var product = await _productService.GetAsync(productId);
        if (product == null)
        {
            ErrorMessage = "Product not found.";
            return RedirectToPage("/User/Products");
        }

        // Check if product is available and has quantity > 0
        if (product.Quantity <= 0)
        {
            ErrorMessage = "This item is out of stock (quantity is 0) and cannot be borrowed.";
            return RedirectToPage(new { id = productId });
        }

        if (product.Status != "available")
        {
            ErrorMessage = $"This item is currently {product.Status} and cannot be borrowed.";
            return RedirectToPage(new { id = productId });
        }

        var userEmail = User.FindFirstValue(ClaimTypes.Email);
        if (string.IsNullOrEmpty(userEmail))
        {
            ErrorMessage = "User email not found. Please log in again.";
            return RedirectToPage(new { id = productId });
        }

        var user = await _userService.GetByEmailAsync(userEmail);
        if (user == null)
        {
            ErrorMessage = "User account not found. Please contact the administrator.";
            return RedirectToPage(new { id = productId });
        }

        // Check if user already has a pending request for this product
        var existingRequests = await _borrowingService.GetByUserIdAsync(user.Id);
        if (existingRequests.Any(r => r.ProductId == productId && r.Status == "pending"))
        {
            ErrorMessage = "You already have a pending borrowing request for this item.";
            return RedirectToPage(new { id = productId });
        }

        try
        {
            await _borrowingService.CreateRequestAsync(productId, product.Name, user.Id, userEmail, BorrowReason);
            Message = "Borrowing request submitted successfully! You will receive an email notification once the admin reviews your request.";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Error submitting request: {ex.Message}";
        }

        return RedirectToPage(new { id = productId });
    }
}


