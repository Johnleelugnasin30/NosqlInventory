using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NoSQlICTinventory.Services;

namespace NoSQlICTinventory.Pages.Account;

public class LoginModel : PageModel
{
    private readonly UserService _userService;
    private readonly LoginHistoryService _historyService;
    private readonly IConfiguration _configuration;
    private readonly ILogger<LoginModel> _logger;
    private readonly OtpService _otpService;
    private readonly EmailService _emailService;

    public LoginModel(
        UserService userService,
        LoginHistoryService historyService,
        IConfiguration configuration,
        ILogger<LoginModel> logger,
        OtpService otpService,
        EmailService emailService)
    {
        _userService = userService;
        _historyService = historyService;
        _configuration = configuration;
        _logger = logger;
        _otpService = otpService;
        _emailService = emailService;
    }

    [BindProperty]
    public InputModel Input { get; set; } = new();

    [BindProperty(SupportsGet = true)]
    public string Mode { get; set; } = "user";

    public string? Message { get; set; }
    public string? ErrorMessage { get; set; }

    public void OnGet()
    {
        Mode = string.IsNullOrEmpty(Mode) ? "user" : Mode;
    }

    public async Task<IActionResult> OnPostRequestOtpAsync([FromBody] OtpRequestModel request)
    {
        if (string.IsNullOrEmpty(request.Email) || string.IsNullOrEmpty(request.Password))
        {
            return new JsonResult(new { success = false, message = "Email and password are required." });
        }

        // Don't send OTP for admin/editor login
        var checkUser = await _userService.GetByEmailAsync(request.Email.Trim());
        if (checkUser != null && 
            (string.Equals(checkUser.Role, "admin", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(checkUser.Role, "editor", StringComparison.OrdinalIgnoreCase)))
        {
            if (BCrypt.Net.BCrypt.Verify(request.Password, checkUser.PasswordHash))
            {
                return new JsonResult(new { success = false, message = "Admin/Editor login detected. Please use admin key modal." });
            }
        }
        
        // Also check for default admin login
        if (string.Equals(request.Email.Trim(), "admin", StringComparison.OrdinalIgnoreCase) 
            && request.Password == "admin123")
        {
            return new JsonResult(new { success = false, message = "Admin login detected. Please use admin key modal." });
        }

        // Validate email format for regular users
        if (!request.Email.Contains("@"))
        {
            return new JsonResult(new { success = false, message = "Please enter a valid email address." });
        }

        var user = await _userService.GetByEmailAsync(request.Email.Trim());
        if (user == null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            return new JsonResult(new { success = false, message = "Invalid credentials." });
        }

        if (!string.Equals(user.Status, "approved", StringComparison.OrdinalIgnoreCase))
        {
            return new JsonResult(new { success = false, message = "Your account is still pending approval." });
        }

        // Generate and send OTP
        try
        {
            // Check if user has valid remembered OTP (30 days)
            bool hasValidRememberedOtp = await _otpService.HasValidRememberedOtpAsync(user.Email);
            if (hasValidRememberedOtp)
            {
                // User has valid remembered OTP, skip OTP requirement
                return new JsonResult(new { success = true, message = "You have a saved login. Proceeding to dashboard...", skipOtp = true });
            }

            // No valid remembered OTP, generate new OTP with default 5-minute expiration
            // Will be extended to 30 days if "Remember me" checkbox is checked during verification
            string otp = await _otpService.GenerateAndStoreAsync(user.Email, rememberFor30Days: false);
            await _emailService.SendOtpAsync(user.Email, otp);
            return new JsonResult(new { success = true, message = "Verification code sent to your email." });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending OTP to {Email}", user.Email);
            return new JsonResult(new { success = false, message = "Error sending OTP. Please try again." });
        }
    }

    public async Task<IActionResult> OnPostAsync()
    {
        Mode = string.IsNullOrEmpty(Mode) ? "user" : Mode;

        // Validate required fields manually (allow "admin" without email format)
        if (string.IsNullOrWhiteSpace(Input.Email) || string.IsNullOrWhiteSpace(Input.Password))
        {
            ErrorMessage = "Email/Username and Password are required.";
            return Page();
        }

        // Check for admin or editor login - check if user exists and has admin/editor role
        var potentialAdminUser = await _userService.GetByEmailAsync(Input.Email.Trim());
        bool isAdminOrEditorLogin = false;
        
        if (potentialAdminUser != null && 
            (string.Equals(potentialAdminUser.Role, "admin", StringComparison.OrdinalIgnoreCase) ||
             string.Equals(potentialAdminUser.Role, "editor", StringComparison.OrdinalIgnoreCase)))
        {
            // Verify password
            if (BCrypt.Net.BCrypt.Verify(Input.Password, potentialAdminUser.PasswordHash))
            {
                isAdminOrEditorLogin = true;
            }
        }
        
        // Also check for default admin login (Email: admin, Password: admin123)
        bool isDefaultAdminLogin = string.Equals(Input.Email.Trim(), "admin", StringComparison.OrdinalIgnoreCase) 
            && Input.Password == "admin123";
        
        if (isDefaultAdminLogin)
        {
            potentialAdminUser = await _userService.GetByEmailAsync("admin") 
                ?? await _userService.GetByEmailAsync("Admin");
            if (potentialAdminUser != null)
            {
                isAdminOrEditorLogin = true;
            }
        }

        if (isAdminOrEditorLogin && potentialAdminUser != null)
        {
            // If admin key not provided, return to show modal
            if (string.IsNullOrEmpty(Input.AdminKey))
            {
                ErrorMessage = "ADMIN_KEY_REQUIRED"; // Special flag for frontend
                return Page();
            }

            // Admin/Editor login flow - verify admin key
            string? adminKeyHash = _configuration["Admin:KeyHash"];
            if (string.IsNullOrEmpty(adminKeyHash) ||
                !BCrypt.Net.BCrypt.Verify(Input.AdminKey, adminKeyHash))
            {
                ErrorMessage = "Invalid admin key.";
                return Page();
            }

            if (!string.Equals(potentialAdminUser.Status, "approved", StringComparison.OrdinalIgnoreCase))
            {
                ErrorMessage = "Account is not approved.";
                return Page();
            }

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, potentialAdminUser.Id),
                new Claim(ClaimTypes.Email, potentialAdminUser.Email),
                new Claim("role", potentialAdminUser.Role),
                new Claim("status", potentialAdminUser.Status)
            };

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);

            await _userService.UpdateLastLoginAsync(potentialAdminUser.Id);
            await _historyService.RecordAsync(potentialAdminUser, HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");

            _logger.LogInformation("{Role} {Email} signed in.", potentialAdminUser.Role, potentialAdminUser.Email);

            // Redirect based on role
            if (string.Equals(potentialAdminUser.Role, "editor", StringComparison.OrdinalIgnoreCase))
            {
                return RedirectToPage("/Editor/Dashboard");
            }

            return RedirectToPage("/Admin/Dashboard");
        }

        // Regular user login flow - validate email format for non-admin/editor users
        if (!isAdminOrEditorLogin && !Input.Email.Contains("@"))
        {
            ErrorMessage = "Please enter a valid email address.";
            return Page();
        }

        var user = await _userService.GetByEmailAsync(Input.Email.Trim());
        if (user == null || !BCrypt.Net.BCrypt.Verify(Input.Password, user.PasswordHash))
        {
            ErrorMessage = "Invalid credentials.";
            return Page();
        }

        if (!string.Equals(user.Status, "approved", StringComparison.OrdinalIgnoreCase))
        {
            ErrorMessage = "Your account is still pending approval.";
            return Page();
        }

        // Check if OTP is required
        if (string.IsNullOrEmpty(Input.Otp))
        {
            // Check if user has a valid remembered OTP (30 days)
            bool hasValidRememberedOtp = await _otpService.HasValidRememberedOtpAsync(user.Email);
            if (!hasValidRememberedOtp)
            {
                // OTP required - return to show modal
                ErrorMessage = "OTP_REQUIRED";
                return Page();
            }
            // If has valid remembered OTP, proceed with login (skip OTP)
        }
        else
        {
            // Validate OTP
            bool isValidOtp = await _otpService.ValidateAsync(user.Email, Input.Otp);
            if (!isValidOtp)
            {
                ErrorMessage = "Invalid or expired verification code.";
                return Page();
            }

            // If "Remember me" is checked, extend OTP expiration to 30 days
            if (Input.RememberOtp)
            {
                // Regenerate and store OTP with 30-day expiration
                await _otpService.GenerateAndStoreAsync(user.Email, rememberFor30Days: true);
            }
            else
            {
                // Clear OTP after successful validation
                await _otpService.ClearAsync(user.Email);
            }
        }

            var userClaims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id),
                new Claim(ClaimTypes.Email, user.Email),
                new Claim("role", user.Role),
                new Claim("status", user.Status)
            };

            var userIdentity = new ClaimsIdentity(userClaims, CookieAuthenticationDefaults.AuthenticationScheme);
            var userPrincipal = new ClaimsPrincipal(userIdentity);
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, userPrincipal);

            await _userService.UpdateLastLoginAsync(user.Id);
            await _historyService.RecordAsync(user, HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown");

            _logger.LogInformation("User {Email} signed in.", user.Email);

            // Check if user needs to set nickname (for regular users only)
            bool needsNickname = string.IsNullOrEmpty(user.Nickname) && 
                                 string.Equals(user.Role, "user", StringComparison.OrdinalIgnoreCase);

            // Redirect based on role
            if (string.Equals(user.Role, "editor", StringComparison.OrdinalIgnoreCase))
            {
                return RedirectToPage("/Editor/Dashboard");
            }
            else if (string.Equals(user.Role, "admin", StringComparison.OrdinalIgnoreCase))
            {
                return RedirectToPage("/Admin/Dashboard");
            }

            // For regular users, redirect to products page (modal will show if nickname not set)
            return RedirectToPage("/User/Products");
    }

    public class InputModel
    {
        [Required]
        public string Email { get; set; } = string.Empty;

        [Required, DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        public string? AdminKey { get; set; }
        
        public string? Otp { get; set; }
        
        public bool RememberOtp { get; set; }
    }

    public class OtpRequestModel
    {
        public string Email { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }
}


