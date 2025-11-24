using Google.Cloud.Firestore;
using NoSQlICTinventory.Models;

namespace NoSQlICTinventory.Services;

public class AdminInitializationService
{
    private readonly UserService _userService;
    private readonly FirestoreDb? _db;
    private readonly bool _useInMemory;
    private const string AdminEmail = "admin";
    private const string AdminPassword = "admin123";

    public AdminInitializationService(UserService userService, FirestoreDb? db = null, ServiceModeOptions? options = null)
    {
        _userService = userService;
        _db = db;
        _useInMemory = db is null || (options?.UseMockData ?? false);
    }

    public async Task InitializeAdminAsync()
    {
        try
        {
            // Check if admin account already exists
            var existingAdmin = await _userService.GetByEmailAsync(AdminEmail);
            
            if (existingAdmin != null)
            {
                // Admin exists, ensure it has correct role and status
                if (!string.Equals(existingAdmin.Role, "admin", StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(existingAdmin.Status, "approved", StringComparison.OrdinalIgnoreCase))
                {
                    await _userService.UpdateRoleAndStatusAsync(existingAdmin.Id, "admin", "approved");
                    Console.WriteLine("[Admin Init] Updated existing admin account role and status.");
                }
                else
                {
                    Console.WriteLine("[Admin Init] Admin account already exists and is properly configured.");
                }
                return;
            }

            // Create new admin account
            string passwordHash = BCrypt.Net.BCrypt.HashPassword(AdminPassword);
            string userId = await _userService.CreateAsync(AdminEmail, passwordHash);
            
            // Set admin role and approved status
            await _userService.UpdateRoleAndStatusAsync(userId, "admin", "approved");
            
            Console.WriteLine($"[Admin Init] Admin account created successfully!");
            Console.WriteLine($"[Admin Init] Email: {AdminEmail}");
            Console.WriteLine($"[Admin Init] Password: {AdminPassword}");
            Console.WriteLine($"[Admin Init] Admin Key: admin123 (from appsettings.json)");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Admin Init] Error initializing admin account: {ex.Message}");
        }
    }
}


