using System.Linq;
using System;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NoSQlICTinventory.Models;
using NoSQlICTinventory.Services;

namespace NoSQlICTinventory.Pages.Admin;

[Authorize(Policy = "AdminOnly")]
public class DashboardModel : PageModel
{
    private readonly ProductService _productService;
    private readonly UserService _userService;
    private readonly LoginHistoryService _loginHistoryService;
    private readonly EmailService _emailService;
    private readonly BorrowingService _borrowingService;
    private readonly AdminMessageService _adminMessageService;
    private readonly OtpService _otpService;

    public DashboardModel(ProductService productService, UserService userService, LoginHistoryService loginHistoryService, EmailService emailService, BorrowingService borrowingService, AdminMessageService adminMessageService, OtpService otpService)
    {
        _productService = productService;
        _userService = userService;
        _loginHistoryService = loginHistoryService;
        _emailService = emailService;
        _borrowingService = borrowingService;
        _adminMessageService = adminMessageService;
        _otpService = otpService;
    }

    public IReadOnlyList<Product> Products { get; set; } = Array.Empty<Product>();
    public IReadOnlyList<AppUser> Users { get; set; } = Array.Empty<AppUser>();
    public IReadOnlyList<LoginHistory> RecentLogins { get; set; } = Array.Empty<LoginHistory>();
    public IReadOnlyList<BorrowRequest> PendingBorrowRequests { get; set; } = Array.Empty<BorrowRequest>();
    public IReadOnlyList<AdminMessage> UnreadMessages { get; set; } = Array.Empty<AdminMessage>();

    public int PendingUsers => Users.Count(u => u.Status?.Equals("pending", StringComparison.OrdinalIgnoreCase) == true);
    public int ApprovedUsers => Users.Count(u => u.Status?.Equals("approved", StringComparison.OrdinalIgnoreCase) == true);
    public int TotalUsers => Users.Count;
    public int AdminUsers => Users.Count(u => u.Role?.Equals("admin", StringComparison.OrdinalIgnoreCase) == true);
    public int TotalProducts => Products.Count;
    public int TotalQuantity => Products.Sum(p => p.Quantity);
    public int CategoriesCount => Products.Select(p => p.Category).Distinct().Count();
    public int TodayLogins => RecentLogins.Count(h => h.Timestamp.ToDateTime().Date == DateTime.Today);
    public int TotalLogins => RecentLogins.Count;

    [TempData]
    public string? Message { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync()
    {
        Products = await _productService.GetAllAsync();
        Users = await _userService.GetAllAsync();
        RecentLogins = await _loginHistoryService.GetAllAsync(50);
        PendingBorrowRequests = await _borrowingService.GetPendingAsync();
        UnreadMessages = await _adminMessageService.GetUnreadAsync(10);
    }
    
    public int UnreadMessagesCount => UnreadMessages.Count;

    public int PendingBorrowRequestsCount => PendingBorrowRequests.Count;

    public async Task<IActionResult> OnPostApproveAsync(string userId)
    {
        if (string.IsNullOrEmpty(userId))
        {
            ErrorMessage = "User ID is required.";
            return RedirectToPage();
        }

        // Get user information before approving
        var user = await _userService.GetByIdAsync(userId);
        if (user == null)
        {
            ErrorMessage = "User not found.";
            return RedirectToPage();
        }

        // Approve the user
        await _userService.ApproveAsync(userId);

        // Send approval email notification with contextual information
        try
        {
            DateTime regDate = user.CreatedAt.ToDateTime();
            await _emailService.SendApprovalEmailAsync(user.Email, user.Email, regDate, user.Role ?? "user");
            Message = "User approved successfully. Approval email sent to user.";
        }
        catch (Exception ex)
        {
            // User is approved but email failed - still show success but log the error
            Message = "User approved successfully. However, failed to send approval email. Please notify the user manually.";
            Console.WriteLine($"Failed to send approval email: {ex.Message}");
        }

        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostEditUserAsync(string userId, string email, string role, string status)
    {
        if (string.IsNullOrEmpty(userId))
        {
            ErrorMessage = "User ID is required.";
            return RedirectToPage();
        }

        if (string.IsNullOrWhiteSpace(email))
        {
            ErrorMessage = "Email is required.";
            return RedirectToPage();
        }

        try
        {
            var existingUser = await _userService.GetByIdAsync(userId);
            if (existingUser == null)
            {
                ErrorMessage = "User not found.";
                return RedirectToPage();
            }

            bool wasApproved = existingUser.Status?.Equals("approved", StringComparison.OrdinalIgnoreCase) == true;
            bool isNowApproved = status?.Equals("approved", StringComparison.OrdinalIgnoreCase) == true;

            // Update the user
            await _userService.UpdateUserAsync(userId, email, role, status);

            // Send approval email if status changed from non-approved to approved
            if (!wasApproved && isNowApproved)
            {
                try
                {
                    DateTime regDate = existingUser.CreatedAt.ToDateTime();
                    await _emailService.SendApprovalEmailAsync(email, email, regDate, role);
                    Message = "User updated successfully. Approval email sent to user.";
                }
                catch (Exception ex)
                {
                    Message = "User updated successfully. However, failed to send approval email.";
                    Console.WriteLine($"Failed to send approval email: {ex.Message}");
                }
            }
            else
            {
                Message = "User updated successfully.";
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Error updating user: {ex.Message}";
        }

        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDeleteUserAsync(string userId)
    {
        if (string.IsNullOrEmpty(userId))
        {
            ErrorMessage = "User ID is required.";
            return RedirectToPage();
        }

        var user = await _userService.GetByIdAsync(userId);
        if (user == null)
        {
            ErrorMessage = "User not found.";
            return RedirectToPage();
        }

        // Prevent deleting yourself
        var currentUserEmail = User.Identity?.Name;
        if (user.Email.Equals(currentUserEmail, StringComparison.OrdinalIgnoreCase))
        {
            ErrorMessage = "You cannot delete your own account.";
            return RedirectToPage();
        }

        // Get user email before deletion to clear OTP
        string userEmail = user.Email;

        // Delete user account
        await _userService.DeleteUserAsync(userId);

        // Clear OTP (including 30-day remembered OTP) for deleted user
        try
        {
            await _otpService.ClearAsync(userEmail);
        }
        catch (Exception ex)
        {
            // Log error but don't fail the deletion
            Console.WriteLine($"Error clearing OTP for deleted user {userEmail}: {ex.Message}");
        }

        Message = "User account deleted successfully. OTP data has been cleared.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRejectAsync(string userId)
    {
        if (string.IsNullOrEmpty(userId))
        {
            ErrorMessage = "User ID is required.";
            return RedirectToPage();
        }

        // Get user email before rejection to clear OTP
        var user = await _userService.GetByIdAsync(userId);
        string? userEmail = user?.Email;

        // Reject user account
        await _userService.RejectAsync(userId);

        // Clear OTP (including 30-day remembered OTP) for rejected user
        if (!string.IsNullOrEmpty(userEmail))
        {
            try
            {
                await _otpService.ClearAsync(userEmail);
            }
            catch (Exception ex)
            {
                // Log error but don't fail the rejection
                Console.WriteLine($"Error clearing OTP for rejected user {userEmail}: {ex.Message}");
            }
        }

        Message = "User registration rejected and removed. OTP data has been cleared.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostCreateEditorAsync(string email, string password)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            ErrorMessage = "Email/Username is required.";
            return RedirectToPage();
        }

        if (string.IsNullOrWhiteSpace(password))
        {
            ErrorMessage = "Password is required.";
            return RedirectToPage();
        }

        // Check if user already exists
        var existingUser = await _userService.GetByEmailAsync(email.Trim());
        if (existingUser != null)
        {
            ErrorMessage = "A user with this email/username already exists.";
            return RedirectToPage();
        }

        try
        {
            // Create editor account
            var editorUser = new AppUser
            {
                Id = Guid.NewGuid().ToString(),
                Email = email.Trim(),
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
                Role = "editor",
                Status = "approved",
                CreatedAt = Google.Cloud.Firestore.Timestamp.GetCurrentTimestamp(),
                ApprovedAt = Google.Cloud.Firestore.Timestamp.GetCurrentTimestamp()
            };

            await _userService.CreateUserAsync(editorUser);
            Message = $"Editor account '{email}' created successfully. The editor can now login using the same admin key modal.";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Error creating editor account: {ex.Message}";
        }

        return RedirectToPage();
    }
}

