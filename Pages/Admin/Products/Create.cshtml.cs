using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using NoSQlICTinventory.Models;
using NoSQlICTinventory.Services;

namespace NoSQlICTinventory.Pages.Admin.Products;

[Authorize(Policy = "AdminOrEditor")]
public class CreateModel : PageModel
{
    private readonly ProductService _productService;

    public CreateModel(ProductService productService)
    {
        _productService = productService;
    }

    [BindProperty]
    public Product Product { get; set; } = new();

    public void OnGet()
    {
        // Set default QR data
        if (string.IsNullOrEmpty(Product.QrData))
        {
            Product.QrData = "/User/ProductDetail/{id}";
        }
        // Set default status
        if (string.IsNullOrEmpty(Product.Status))
        {
            Product.Status = "available";
        }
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
            
            // Generate product ID first
            Product.Id = Guid.NewGuid().ToString();
            
            // Replace {id} placeholder in QR data with actual product ID
            if (!string.IsNullOrEmpty(Product.QrData))
            {
                Product.QrData = Product.QrData.Replace("{id}", Product.Id);
            }
            
            await _productService.CreateAsync(Product, userEmail);
            TempData["Message"] = "Product created successfully!";
            return RedirectToPage("/Admin/Products");
        }
        catch (Exception ex)
        {
            ModelState.AddModelError("", $"Error creating product: {ex.Message}");
            return Page();
        }
    }
}

