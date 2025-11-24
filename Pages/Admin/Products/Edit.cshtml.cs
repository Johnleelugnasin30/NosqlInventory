using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NoSQlICTinventory.Models;
using NoSQlICTinventory.Services;

namespace NoSQlICTinventory.Pages.Admin.Products;

[Authorize(Policy = "AdminOrEditor")]
public class EditModel : PageModel
{
    private readonly ProductService _productService;

    public EditModel(ProductService productService)
    {
        _productService = productService;
    }

    [BindProperty]
    public Product Product { get; set; } = new();

    public async Task<IActionResult> OnGetAsync(string? id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return RedirectToPage("/Admin/Products");
        }

        var product = await _productService.GetAsync(id);
        if (product == null)
        {
            TempData["ErrorMessage"] = "Product not found.";
            return RedirectToPage("/Admin/Products");
        }

        Product = product;
        
        // Set default QR data if empty
        if (string.IsNullOrEmpty(Product.QrData))
        {
            Product.QrData = $"/User/ProductDetail/{Product.Id}";
        }
        
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        try
        {
            string userEmail = User.Identity?.Name ?? "admin@example.com";
            
            // Image URL will be automatically set based on category in ProductService
            await _productService.UpdateAsync(Product, userEmail);
            TempData["Message"] = "Product updated successfully! QR code regenerated with updated information.";
            return RedirectToPage("/Admin/Products");
        }
        catch (Exception ex)
        {
            ModelState.AddModelError("", $"Error updating product: {ex.Message}");
            return Page();
        }
    }
}

