using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NoSQlICTinventory.Models;
using NoSQlICTinventory.Services;

namespace NoSQlICTinventory.Pages.User;

[Authorize(Policy = "ApprovedUser")]
public class ProductsModel : PageModel
{
    private readonly ProductService _productService;
    private readonly UserService _userService;

    public ProductsModel(ProductService productService, UserService userService)
    {
        _productService = productService;
        _userService = userService;
    }

    public IReadOnlyList<Product> Items { get; set; } = Array.Empty<Product>();
    public AppUser? CurrentUser { get; set; }

    public async Task OnGetAsync()
    {
        Items = await _productService.GetAllAsync();
        
        var userEmail = User.Identity?.Name ?? "";
        if (!string.IsNullOrEmpty(userEmail))
        {
            CurrentUser = await _userService.GetByEmailAsync(userEmail);
        }
    }
}



