using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NoSQlICTinventory.Models;
using NoSQlICTinventory.Services;

namespace NoSQlICTinventory.Pages.User;

[Authorize(Policy = "ApprovedUser")]
public class SettingsModel : PageModel
{
    private readonly UserService _userService;
    private readonly ProductService _productService;
    private readonly BorrowingService _borrowingService;
    private readonly LoginHistoryService _loginHistoryService;
    private readonly AdminMessageService _adminMessageService;

    public SettingsModel(UserService userService, ProductService productService, BorrowingService borrowingService, LoginHistoryService loginHistoryService, AdminMessageService adminMessageService)
    {
        _userService = userService;
        _productService = productService;
        _borrowingService = borrowingService;
        _loginHistoryService = loginHistoryService;
        _adminMessageService = adminMessageService;
    }

    public AppUser? CurrentUser { get; set; }
    
    // System Information Stats
    public int TotalProducts { get; set; }
    public int AvailableProducts { get; set; }
    public int MyBorrowRequests { get; set; }
    public int MyPendingRequests { get; set; }
    public int MyApprovedRequests { get; set; }
    public int TotalLogins { get; set; }

    [TempData]
    public string? Message { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync()
    {
        var userEmail = User.Identity?.Name ?? "";
        if (!string.IsNullOrEmpty(userEmail))
        {
            // Always fetch fresh data from database (real-time)
            CurrentUser = await _userService.GetByEmailAsync(userEmail);
            
            if (CurrentUser != null)
            {
                // Fetch system statistics from database (real-time data)
                try
                {
                    // Get all products from database
                    var products = await _productService.GetAllAsync();
                    TotalProducts = products.Count;
                    AvailableProducts = products.Count(p => p.Status == "available" && p.Quantity > 0);
                    
                    // Get user's borrow requests from database
                    var myRequests = await _borrowingService.GetByUserIdAsync(CurrentUser.Id);
                    MyBorrowRequests = myRequests.Count;
                    MyPendingRequests = myRequests.Count(r => r.Status == "pending");
                    MyApprovedRequests = myRequests.Count(r => r.Status == "approved");
                    
                    // Get login history from database
                    var loginHistory = await _loginHistoryService.GetByUserIdAsync(CurrentUser.Id);
                    TotalLogins = loginHistory.Count;
                }
                catch (Exception ex)
                {
                    // If services fail, use default values
                    TotalProducts = 0;
                    AvailableProducts = 0;
                    MyBorrowRequests = 0;
                    MyPendingRequests = 0;
                    MyApprovedRequests = 0;
                    TotalLogins = 0;
                    Console.WriteLine($"Error fetching settings data: {ex.Message}");
                }
            }
        }
    }

    // Removed UpdateProfile handler - nickname is now set during registration only

    public async Task<IActionResult> OnPostChangePasswordAsync(string currentPassword, string newPassword, string confirmPassword)
    {
        if (string.IsNullOrWhiteSpace(currentPassword) || string.IsNullOrWhiteSpace(newPassword))
        {
            ErrorMessage = "All password fields are required.";
            return RedirectToPage();
        }

        if (newPassword != confirmPassword)
        {
            ErrorMessage = "New password and confirmation do not match.";
            return RedirectToPage();
        }

        if (newPassword.Length < 6)
        {
            ErrorMessage = "Password must be at least 6 characters long.";
            return RedirectToPage();
        }

        var userEmail = User.Identity?.Name ?? "";
        if (string.IsNullOrEmpty(userEmail))
        {
            ErrorMessage = "User not found.";
            return RedirectToPage();
        }

        var user = await _userService.GetByEmailAsync(userEmail);
        if (user == null)
        {
            ErrorMessage = "User not found.";
            return RedirectToPage();
        }

        // Verify current password
        if (!BCrypt.Net.BCrypt.Verify(currentPassword, user.PasswordHash))
        {
            ErrorMessage = "Current password is incorrect.";
            return RedirectToPage();
        }

        try
        {
            // Update password
            string newPasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
            await _userService.UpdatePasswordAsync(user.Id, newPasswordHash);
            Message = "Password changed successfully.";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Error changing password: {ex.Message}";
        }

        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostSendMessageToAdminAsync(string subject, string message)
    {
        var userEmail = User.Identity?.Name ?? "";
        if (string.IsNullOrEmpty(userEmail))
        {
            ErrorMessage = "User session expired. Please log in again.";
            return RedirectToPage("/Account/Login");
        }

        var user = await _userService.GetByEmailAsync(userEmail);
        if (user == null)
        {
            ErrorMessage = "User account not found.";
            return RedirectToPage();
        }

        try
        {
            // Get user's display name (nickname or email)
            string userName = !string.IsNullOrEmpty(user.Nickname) ? user.Nickname : user.Email;
            
            // Create admin message
            await _adminMessageService.CreateAsync(user.Id, user.Email, userName, subject, message);
            Message = $"Your message '{subject}' has been sent to the administrator. They will contact you soon.";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Error sending message: {ex.Message}";
        }

        return RedirectToPage();
    }
}

