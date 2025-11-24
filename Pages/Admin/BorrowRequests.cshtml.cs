using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NoSQlICTinventory.Models;
using NoSQlICTinventory.Services;

namespace NoSQlICTinventory.Pages.Admin;

[Authorize(Policy = "AdminOnly")]
public class BorrowRequestsModel : PageModel
{
    private readonly BorrowingService _borrowingService;
    private readonly ProductService _productService;
    private readonly EmailService _emailService;

    public BorrowRequestsModel(BorrowingService borrowingService, ProductService productService, EmailService emailService)
    {
        _borrowingService = borrowingService;
        _productService = productService;
        _emailService = emailService;
    }

    public IReadOnlyList<BorrowRequest> Requests { get; set; } = Array.Empty<BorrowRequest>();
    public IReadOnlyList<BorrowRequest> PendingRequests { get; set; } = Array.Empty<BorrowRequest>();

    [TempData]
    public string? Message { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    [BindProperty]
    public string? RejectionReason { get; set; }

    public async Task OnGetAsync()
    {
        Requests = await _borrowingService.GetAllAsync();
        PendingRequests = await _borrowingService.GetPendingAsync();
    }

    public async Task<IActionResult> OnPostApproveAsync(string requestId)
    {
        if (string.IsNullOrEmpty(requestId))
        {
            ErrorMessage = "Request ID is required.";
            return RedirectToPage();
        }

        var request = await _borrowingService.GetByIdAsync(requestId);
        if (request == null)
        {
            ErrorMessage = "Borrowing request not found.";
            return RedirectToPage();
        }

        var product = await _productService.GetAsync(request.ProductId);
        if (product == null)
        {
            ErrorMessage = "Product not found.";
            return RedirectToPage();
        }

        // Check if product is still available
        if (product.Status != "available")
        {
            ErrorMessage = $"Product is currently {product.Status} and cannot be borrowed.";
            return RedirectToPage();
        }

        var adminEmail = User.FindFirst(ClaimTypes.Email)?.Value ?? User.Identity?.Name ?? "admin";

        try
        {
            // Check if product has available quantity
            if (product.Quantity <= 0)
            {
                ErrorMessage = "Product quantity is zero. Cannot approve borrowing request.";
                return RedirectToPage();
            }

            // Approve the request
            await _borrowingService.ApproveAsync(requestId, adminEmail);

            // Decrease product quantity by 1
            product.Quantity -= 1;
            
            // Update product status - if quantity reaches 0, mark as borrowed, otherwise keep as available
            if (product.Quantity == 0)
            {
                product.Status = "borrowed";
            }
            else
            {
                product.Status = "available"; // Keep available if quantity > 0
            }
            
            await _productService.UpdateAsync(product, adminEmail);

            // Send approval email
            try
            {
                await _emailService.SendBorrowApprovalEmailAsync(request.UserEmail, request.ProductName, request.Reason);
                Message = "Borrowing request approved successfully. Email notification sent to user.";
            }
            catch (Exception ex)
            {
                Message = "Borrowing request approved successfully. However, failed to send email notification.";
                Console.WriteLine($"Failed to send approval email: {ex.Message}");
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Error approving request: {ex.Message}";
        }

        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRejectAsync(string requestId)
    {
        if (string.IsNullOrEmpty(requestId))
        {
            ErrorMessage = "Request ID is required.";
            return RedirectToPage();
        }

        var request = await _borrowingService.GetByIdAsync(requestId);
        if (request == null)
        {
            ErrorMessage = "Borrowing request not found.";
            return RedirectToPage();
        }

        var adminEmail = User.FindFirst(ClaimTypes.Email)?.Value ?? User.Identity?.Name ?? "admin";

        try
        {
            // Reject the request
            await _borrowingService.RejectAsync(requestId, adminEmail, RejectionReason);

            // Send rejection email
            try
            {
                await _emailService.SendBorrowRejectionEmailAsync(request.UserEmail, request.ProductName, RejectionReason);
                Message = "Borrowing request rejected. Email notification sent to user.";
            }
            catch (Exception ex)
            {
                Message = "Borrowing request rejected. However, failed to send email notification.";
                Console.WriteLine($"Failed to send rejection email: {ex.Message}");
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Error rejecting request: {ex.Message}";
        }

        return RedirectToPage();
    }
}

