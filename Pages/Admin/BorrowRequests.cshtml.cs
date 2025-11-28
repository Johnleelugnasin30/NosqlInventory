using System.Security.Claims;
using Google.Cloud.Firestore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NoSQlICTinventory.Models;
using NoSQlICTinventory.Services;

namespace NoSQlICTinventory.Pages.Admin;

[Authorize(Policy = "AdminOrEditor")]
public class BorrowRequestsModel : PageModel
{
    private readonly BorrowingService _borrowingService;
    private readonly ProductService _productService;
    private readonly EmailService _emailService;
    private readonly QrCodeService? _qrCodeService;
    private readonly IHttpContextAccessor? _httpContextAccessor;

    public BorrowRequestsModel(BorrowingService borrowingService, ProductService productService, EmailService emailService, QrCodeService? qrCodeService = null, IHttpContextAccessor? httpContextAccessor = null)
    {
        _borrowingService = borrowingService;
        _productService = productService;
        _emailService = emailService;
        _qrCodeService = qrCodeService;
        _httpContextAccessor = httpContextAccessor;
    }

    public IReadOnlyList<BorrowRequest> Requests { get; set; } = Array.Empty<BorrowRequest>();
    public IReadOnlyList<BorrowRequest> PendingRequests { get; set; } = Array.Empty<BorrowRequest>();

    [TempData]
    public string? Message { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    [BindProperty]
    public string? RejectionReason { get; set; }

    [BindProperty]
    public List<string> SelectedRequestIds { get; set; } = new();

    public bool IsSuperAdmin { get; set; }

    public async Task OnGetAsync()
    {
        Requests = await _borrowingService.GetAllAsync();
        PendingRequests = await _borrowingService.GetPendingAsync();
        
        var userEmail = User.FindFirst(ClaimTypes.Email)?.Value ?? User.Identity?.Name ?? "";
        IsSuperAdmin = string.Equals(userEmail, "admin", StringComparison.OrdinalIgnoreCase);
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

        // Validate that user has set from/to dates
        if (request.FromDate == null || request.ToDate == null)
        {
            ErrorMessage = "User must specify From Date and To Date when requesting. Please ask the user to resubmit with dates.";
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

            // Use user's requested dates
            var borrowDate = request.FromDate!.Value.ToDateTime();
            var dueDate = request.ToDate!.Value.ToDateTime();

            // Generate QR code for this borrow request
            string? qrCodeUrl = null;
            if (_qrCodeService != null)
            {
                try
                {
                    qrCodeUrl = _qrCodeService.GenerateBorrowRequestQrCode(
                        requestId,
                        product.Id,
                        product.Name,
                        borrowDate,
                        dueDate,
                        product.ImageUrl
                    );
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error generating QR code: {ex.Message}");
                    // Continue without QR code - it's not critical
                }
            }

            // Approve the request using user's dates
            await _borrowingService.ApproveAsync(
                requestId,
                adminEmail,
                qrCodeUrl
            );

            // Decrease product quantity by 1
            product.Quantity -= 1;
            
            // Update product status based on quantity
            // If quantity = 0, mark as borrowed (all items borrowed)
            // Otherwise, keep as available
            if (product.Quantity == 0)
            {
                product.Status = "borrowed";
            }
            else
            {
                product.Status = "available";
            }
            
            await _productService.UpdateAsync(product, adminEmail);

            // Send approval email with QR code and due date information
            try
            {
                // Get base URL for QR code image embedding
                string? baseUrl = null;
                if (_httpContextAccessor?.HttpContext != null)
                {
                    var httpRequest = _httpContextAccessor.HttpContext.Request;
                    baseUrl = $"{httpRequest.Scheme}://{httpRequest.Host}";
                }
                
                await _emailService.SendBorrowApprovalEmailAsync(request.UserEmail, request.ProductName, request.Reason, dueDate, qrCodeUrl, baseUrl);
                
                Message = "Borrowing request approved successfully. Email notification with QR code sent to user.";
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

    public async Task<IActionResult> OnPostProcessReturnAsync(string requestId)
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

        if (request.Status != "approved" && request.Status != "return_requested")
        {
            ErrorMessage = "Only approved or return-requested items can be processed for return.";
            return RedirectToPage();
        }

        try
        {
            var adminEmail = User.FindFirst(ClaimTypes.Email)?.Value ?? User.Identity?.Name ?? "admin";
            
            // Process the return
            await _borrowingService.ProcessReturnAsync(requestId, adminEmail);

            // Get the product and update stock
            var product = await _productService.GetAsync(request.ProductId);
            if (product != null)
            {
                // Increase quantity by 1
                product.Quantity += 1;
                
                // Update product status based on quantity
                // If quantity > 0, set to available
                // If quantity is still 0, keep as borrowed
                if (product.Quantity > 0)
                {
                    product.Status = "available";
                }
                
                await _productService.UpdateAsync(product, adminEmail);
            }

            // Send return confirmation email
            try
            {
                await _emailService.SendReturnConfirmationEmailAsync(request.UserEmail, request.ProductName);
                Message = $"Return processed successfully. Stock updated. Confirmation email sent to {request.UserEmail}.";
            }
            catch (Exception ex)
            {
                Message = "Return processed successfully. Stock updated. However, failed to send confirmation email.";
                Console.WriteLine($"Failed to send return confirmation email: {ex.Message}");
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Error processing return: {ex.Message}";
        }

        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDeleteSelectedAsync()
    {
        var userEmail = User.FindFirst(ClaimTypes.Email)?.Value ?? User.Identity?.Name ?? "";
        var isSuperAdmin = string.Equals(userEmail, "admin", StringComparison.OrdinalIgnoreCase);
        
        if (!isSuperAdmin)
        {
            ErrorMessage = "Only super admin can delete transactions.";
            return RedirectToPage();
        }

        if (SelectedRequestIds == null || !SelectedRequestIds.Any())
        {
            ErrorMessage = "No transactions selected for deletion.";
            return RedirectToPage();
        }

        try
        {
            await _borrowingService.DeleteMultipleAsync(SelectedRequestIds);
            Message = $"Successfully deleted {SelectedRequestIds.Count} transaction(s).";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Error deleting transactions: {ex.Message}";
        }

        return RedirectToPage();
    }

    public async Task<IActionResult> OnGetExportCsvAsync()
    {
        var userEmail = User.FindFirst(ClaimTypes.Email)?.Value ?? User.Identity?.Name ?? "";
        var isSuperAdmin = string.Equals(userEmail, "admin", StringComparison.OrdinalIgnoreCase);
        
        if (!isSuperAdmin)
        {
            return Forbid();
        }

        var allRequests = await _borrowingService.GetAllAsync();
        
        var csv = new System.Text.StringBuilder();
        csv.AppendLine("User Email,Product Name,Reason,Status,Requested Date,Borrow Date,Due Date,Return Date,Processed By");
        
        foreach (var request in allRequests.OrderByDescending(r => r.RequestedAt.ToDateTime()))
        {
            csv.AppendLine($"{request.UserEmail}," +
                          $"\"{request.ProductName}\"," +
                          $"\"{request.Reason ?? ""}\"," +
                          $"{request.Status}," +
                          $"{request.RequestedAt.ToDateTime().ToLocalTime():yyyy-MM-dd HH:mm:ss}," +
                          $"{(request.BorrowDate?.ToDateTime().ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "")}," +
                          $"{(request.DueDate?.ToDateTime().ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "")}," +
                          $"{(request.ReturnDate?.ToDateTime().ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "")}," +
                          $"{request.ProcessedBy ?? ""}");
        }

        var bytes = System.Text.Encoding.UTF8.GetBytes(csv.ToString());
        return File(bytes, "text/csv", $"borrow_history_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
    }
}

