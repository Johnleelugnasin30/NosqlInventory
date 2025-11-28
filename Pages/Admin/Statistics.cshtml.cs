using Google.Cloud.Firestore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NoSQlICTinventory.Models;
using NoSQlICTinventory.Services;

namespace NoSQlICTinventory.Pages.Admin;

[Authorize(Policy = "AdminOrEditor")]
public class StatisticsModel : PageModel
{
    private readonly BorrowingService _borrowingService;
    private readonly ProductService _productService;
    private readonly LoginHistoryService _loginHistoryService;

    public StatisticsModel(BorrowingService borrowingService, ProductService productService, LoginHistoryService loginHistoryService)
    {
        _borrowingService = borrowingService;
        _productService = productService;
        _loginHistoryService = loginHistoryService;
    }

    public Dictionary<string, int> ProductBorrowCounts { get; set; } = new();
    public Dictionary<string, int> StatusBreakdown { get; set; } = new();
    public Dictionary<string, TimeSpan> UserUsageTimes { get; set; } = new();
    public int SelectedDays { get; set; } = 7;
    public int TotalProducts { get; set; }
    public int TotalBorrows { get; set; }
    public int ActiveBorrows { get; set; }
    public int PendingRequests { get; set; }

    [BindProperty(SupportsGet = true)]
    public int? Days { get; set; }

    public async Task OnGetAsync()
    {
        SelectedDays = Days ?? 7;
        var cutoffDate = DateTime.UtcNow.AddDays(-SelectedDays);

        var allRequests = await _borrowingService.GetAllAsync();
        
        // Filter requests within the selected time range
        var filteredRequests = allRequests
            .Where(r => r.RequestedAt.ToDateTime() >= cutoffDate)
            .ToList();

        // Group by product name and count
        ProductBorrowCounts = filteredRequests
            .GroupBy(r => r.ProductName)
            .ToDictionary(g => g.Key, g => g.Count())
            .OrderByDescending(kvp => kvp.Value)
            .Take(10) // Top 10 most borrowed
            .ToDictionary(kvp => kvp.Key, kvp => kvp.Value);

        // Calculate status breakdown (most useful for inventory management)
        var allProducts = await _productService.GetAllAsync();
        StatusBreakdown = allProducts
            .GroupBy(p => p.Status)
            .ToDictionary(g => g.Key, g => g.Count());

        // Calculate KPIs
        TotalProducts = allProducts.Count;
        TotalBorrows = allRequests.Count(r => r.Status == "approved" || r.Status == "returned");
        ActiveBorrows = allRequests.Count(r => r.Status == "approved" && r.ReturnDate == null);
        PendingRequests = allRequests.Count(r => r.Status == "pending");

        // Calculate user system usage time
        var loginHistory = await _loginHistoryService.GetAllAsync();
        
        var recentLogins = loginHistory
            .Where(l => l.Timestamp.ToDateTime() >= cutoffDate)
            .GroupBy(l => l.Email)
            .ToList();

        UserUsageTimes = recentLogins.ToDictionary(
            g => g.Key,
            g =>
            {
                var totalTime = TimeSpan.Zero;
                foreach (var login in g.OrderBy(l => l.Timestamp.ToDateTime()))
                {
                    var loginTime = login.Timestamp.ToDateTime();   
                    var logoutTime = login.LogoutTimestamp?.ToDateTime() ?? DateTime.UtcNow;
                    totalTime += logoutTime - loginTime;
                }
                return totalTime;
            }
        );
    }
}

