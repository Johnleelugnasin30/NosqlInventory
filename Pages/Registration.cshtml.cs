using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NoSQlICTinventory.Services;

namespace NoSQlICTinventory.Pages;

public class RegisterModel : PageModel
{
    private readonly UserService _userService;
    private readonly AuditService _auditService;

    public RegisterModel(UserService userService, AuditService auditService)
    {
        _userService = userService;
        _auditService = auditService;
    }

    [BindProperty]
    public InputModel Input { get; set; } = new();

    public string? SuccessMessage { get; set; }
    public string? ErrorMessage { get; set; }

    public class InputModel
    {
        [Required, EmailAddress]
        public string Email { get; set; } = string.Empty;

        [Required, DataType(DataType.Password), MinLength(8)]
        public string Password { get; set; } = string.Empty;

        [Required, DataType(DataType.Password), Compare(nameof(Password))]
        public string ConfirmPassword { get; set; } = string.Empty;

        public string? Nickname { get; set; }
    }

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid)
            return Page();

        var existing = await _userService.GetByEmailAsync(Input.Email);
        if (existing != null)
        {
            ErrorMessage = "Email already registered.";
            return Page();
        }

        string hash = BCrypt.Net.BCrypt.HashPassword(Input.Password);
        string userId = await _userService.CreateAsync(Input.Email, hash);
        
        // If nickname is provided, update the user profile
        if (!string.IsNullOrWhiteSpace(Input.Nickname))
        {
            await _userService.UpdateProfileAsync(userId, Input.Nickname.Trim(), null);
        }

        await _auditService.LogAsync(
            actorId: userId,
            actionType: "UserRegistered",
            targetCollection: "users",
            targetId: userId,
            diff: new Dictionary<string, object>
            {
                { "email", Input.Email.ToLower() },
                { "status", "pending" }
            });

        SuccessMessage = "Account created. Please wait for admin approval.";
        ModelState.Clear();
        Input = new InputModel();
        return Page();
    }
}