using System.Collections.Concurrent;
using Google.Cloud.Firestore;
using NoSQlICTinventory.Models;

namespace NoSQlICTinventory.Services;

public class ProductService
{
    private readonly FirestoreDb? _db;
    private readonly bool _useInMemory;
    private readonly QrCodeService? _qrCodeService;
    private const string CollectionName = "products";
    private static readonly ConcurrentDictionary<string, Product> InMemoryProducts = new();
    private static bool _seeded;

    public ProductService(FirestoreDb? db = null, ServiceModeOptions? options = null, QrCodeService? qrCodeService = null)
    {
        _db = db;
        _useInMemory = db is null || (options?.UseMockData ?? false);
        _qrCodeService = qrCodeService;

        if (_useInMemory)
        {
            SeedProducts();
        }
    }

    public async Task<IReadOnlyList<Product>> GetAllAsync()
    {
        if (_useInMemory)
        {
            return await Task.FromResult(InMemoryProducts.Values
                .Where(p => !p.IsDeleted && !p.Name.StartsWith("[Category Placeholder:", StringComparison.OrdinalIgnoreCase))
                .ToList());
        }

        // Get all products and filter in memory to handle products without IsDeleted field
        QuerySnapshot snapshot = await _db!.Collection(CollectionName)
            .GetSnapshotAsync();
        
        return snapshot.Documents
            .Select(d => d.ConvertTo<Product>())
            .Where(p => !p.IsDeleted && !p.Name.StartsWith("[Category Placeholder:", StringComparison.OrdinalIgnoreCase)) // Filter out deleted products and placeholder products
            .ToList();
    }

    public async Task<IReadOnlyList<Product>> GetDeletedAsync()
    {
        if (_useInMemory)
        {
            return await Task.FromResult(InMemoryProducts.Values.Where(p => p.IsDeleted).ToList());
        }

        QuerySnapshot snapshot = await _db!.Collection(CollectionName)
            .WhereEqualTo("IsDeleted", true)
            .GetSnapshotAsync();
        return snapshot.Documents.Select(d => d.ConvertTo<Product>()).ToList();
    }

    public async Task<Product?> GetAsync(string id)
    {
        if (_useInMemory)
        {
            InMemoryProducts.TryGetValue(id, out var product);
            return await Task.FromResult(product);
        }

        DocumentSnapshot snap = await _db!.Collection(CollectionName).Document(id).GetSnapshotAsync();
        var foundProduct = snap.Exists ? snap.ConvertTo<Product>() : null;
        // Return product even if deleted (for recycle bin access)
        return foundProduct;
    }

    public async Task<string> CreateAsync(Product product, string updatedBy)
    {
        product.Id = Guid.NewGuid().ToString();
        product.LastUpdatedAt = Timestamp.GetCurrentTimestamp();
        product.LastUpdatedBy = updatedBy;

        // Set category-based image URL if ImageUrl is empty
        if (string.IsNullOrWhiteSpace(product.ImageUrl))
        {
            product.ImageUrl = CategoryImageService.GetImageUrl(product.Category);
        }

        // Set status automatically based on quantity
        if (string.IsNullOrWhiteSpace(product.Status))
        {
            if (product.Quantity > 0)
            {
                product.Status = "available";
            }
            else
            {
                product.Status = "borrowed";
            }
        }

        // Generate QR code for the product
        if (_qrCodeService != null && string.IsNullOrWhiteSpace(product.QrUrl))
        {
            try
            {
                // Use QR detail page that shows full product information
                string qrData = $"/QR/ProductDetail/{product.Id}";
                product.QrData = qrData; // Store QR data for reference
                product.QrUrl = _qrCodeService.GenerateQrCode(
                    product.Id,
                    qrData,
                    product.ImageUrl,
                    product.Name,
                    product.Description
                );
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error generating QR code for product: {ex.Message}");
                // Continue without QR code - it's not critical
            }
        }

        if (_useInMemory)
        {
            InMemoryProducts[product.Id] = product;
            return await Task.FromResult(product.Id);
        }

        DocumentReference doc = _db!.Collection(CollectionName).Document(product.Id);
        await doc.SetAsync(product);
        return doc.Id;
    }

    public async Task UpdateAsync(Product product, string updatedBy)
    {
        product.LastUpdatedAt = Timestamp.GetCurrentTimestamp();
        product.LastUpdatedBy = updatedBy;

        // Get the original product to check if category changed
        var originalProduct = await GetAsync(product.Id);
        
        // Update category-based image URL if category changed or ImageUrl is empty
        bool categoryChanged = originalProduct != null && !originalProduct.Category.Equals(product.Category, StringComparison.OrdinalIgnoreCase);
        
        if (categoryChanged || string.IsNullOrWhiteSpace(product.ImageUrl))
        {
            product.ImageUrl = CategoryImageService.GetImageUrl(product.Category);
        }

        // Regenerate QR code with updated product information (always regenerate to ensure it's up to date)
        if (_qrCodeService != null)
        {
            try
            {
                // Update QR data to point to QR detail page
                string qrData = $"/QR/ProductDetail/{product.Id}";
                product.QrData = qrData;
                
                // Regenerate QR code with updated information including new category image if changed
                product.QrUrl = _qrCodeService.GenerateQrCode(
                    product.Id,
                    qrData,
                    product.ImageUrl, // Use updated image URL (may be new category image)
                    product.Name,
                    product.Description
                );
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error regenerating QR code for product: {ex.Message}");
                // Continue without QR code update - it's not critical
            }
        }

        if (_useInMemory)
        {
            InMemoryProducts[product.Id] = product;
            await Task.CompletedTask;
            return;
        }

        // Use UpdateAsync instead of SetAsync to avoid overwriting fields that might not be in the model
        var updates = new Dictionary<string, object>
        {
            { "Name", product.Name },
            { "Description", product.Description },
            { "Category", product.Category },
            { "Quantity", product.Quantity },
            { "Status", product.Status },
            { "ImageUrl", product.ImageUrl },
            { "LastUpdatedAt", product.LastUpdatedAt },
            { "LastUpdatedBy", product.LastUpdatedBy },
            { "QrData", product.QrData ?? "" },
            { "QrUrl", product.QrUrl ?? "" }
        };

        await _db!.Collection(CollectionName).Document(product.Id).UpdateAsync(updates);
    }

    public async Task DeleteAsync(string id, string deletedBy)
    {
        // Soft delete - move to recycle bin
        var product = await GetAsync(id);
        if (product == null) return;

        product.IsDeleted = true;
        product.DeletedAt = Timestamp.GetCurrentTimestamp();
        product.DeletedBy = deletedBy;

        if (_useInMemory)
        {
            InMemoryProducts[product.Id] = product;
            await Task.CompletedTask;
            return;
        }

        await _db!.Collection(CollectionName).Document(id).UpdateAsync(new Dictionary<string, object>
        {
            { "IsDeleted", true },
            { "DeletedAt", Timestamp.GetCurrentTimestamp() },
            { "DeletedBy", deletedBy }
        });
    }

    public async Task RestoreAsync(string id, string restoredBy)
    {
        var product = await GetAsync(id);
        if (product == null) return;

        product.IsDeleted = false;
        product.DeletedAt = null;
        product.DeletedBy = null;
        product.LastUpdatedBy = restoredBy;
        product.LastUpdatedAt = Timestamp.GetCurrentTimestamp();

        if (_useInMemory)
        {
            InMemoryProducts[product.Id] = product;
            await Task.CompletedTask;
            return;
        }

        await _db!.Collection(CollectionName).Document(id).UpdateAsync(new Dictionary<string, object>
        {
            { "IsDeleted", false },
            { "DeletedAt", null },
            { "DeletedBy", null },
            { "LastUpdatedBy", restoredBy },
            { "LastUpdatedAt", Timestamp.GetCurrentTimestamp() }
        });
    }

    public async Task PermanentDeleteAsync(string id)
    {
        // Permanent delete - remove from database
        Product? product = await GetAsync(id);
        
        if (_useInMemory)
        {
            InMemoryProducts.TryRemove(id, out _);
            if (product != null && _qrCodeService != null)
            {
                _qrCodeService.DeleteQrCode(product.QrUrl);
            }
            await Task.CompletedTask;
            return;
        }

        await _db!.Collection(CollectionName).Document(id).DeleteAsync();
        if (product != null && _qrCodeService != null)
        {
            _qrCodeService.DeleteQrCode(product.QrUrl);
        }
    }

    private void SeedProducts()
    {
        if (_seeded)
        {
            return;
        }

        var timestamp = Timestamp.GetCurrentTimestamp();
        var samples = new[]
        {
            new Product
            {
                Id = Guid.NewGuid().ToString(),
                Name = "Dell Latitude 7420",
                Description = "Intel Core i7-1185G7, 16GB RAM, 512GB SSD, 14-inch FHD Display",
                Category = "Laptop",
                Quantity = 8,
                QrUrl = "/qr/demo-laptop1.png",
                LastUpdatedBy = "admin@example.com",
                LastUpdatedAt = timestamp
            },
            new Product
            {
                Id = Guid.NewGuid().ToString(),
                Name = "HP EliteBook 840 G8",
                Description = "Intel Core i5-1135G7, 8GB RAM, 256GB SSD, 14-inch Display",
                Category = "Laptop",
                Quantity = 5,
                QrUrl = "/qr/demo-laptop2.png",
                LastUpdatedBy = "admin@example.com",
                LastUpdatedAt = timestamp
            },
            new Product
            {
                Id = Guid.NewGuid().ToString(),
                Name = "Lenovo ThinkPad X1 Carbon",
                Description = "Intel Core i7-1165G7, 16GB RAM, 1TB SSD, 14-inch 4K Display",
                Category = "Laptop",
                Quantity = 3,
                QrUrl = "/qr/demo-laptop3.png",
                LastUpdatedBy = "admin@example.com",
                LastUpdatedAt = timestamp
            },
            new Product
            {
                Id = Guid.NewGuid().ToString(),
                Name = "Dell OptiPlex 7090",
                Description = "Intel Core i5-11500, 8GB RAM, 256GB SSD, Windows 11 Pro",
                Category = "Desktop",
                Quantity = 12,
                QrUrl = "/qr/demo-desktop1.png",
                LastUpdatedBy = "admin@example.com",
                LastUpdatedAt = timestamp
            },
            new Product
            {
                Id = Guid.NewGuid().ToString(),
                Name = "HP ProDesk 600 G6",
                Description = "Intel Core i7-10700, 16GB RAM, 512GB SSD, Windows 11 Pro",
                Category = "Desktop",
                Quantity = 6,
                QrUrl = "/qr/demo-desktop2.png",
                LastUpdatedBy = "admin@example.com",
                LastUpdatedAt = timestamp
            },
            new Product
            {
                Id = Guid.NewGuid().ToString(),
                Name = "Canon EOS R6",
                Description = "20.1MP Full-Frame Mirrorless Camera, 4K Video Recording",
                Category = "Camera",
                Quantity = 4,
                QrUrl = "/qr/demo-camera1.png",
                LastUpdatedBy = "admin@example.com",
                LastUpdatedAt = timestamp
            },
            new Product
            {
                Id = Guid.NewGuid().ToString(),
                Name = "Sony Alpha 7 III",
                Description = "24.2MP Full-Frame Mirrorless Camera, 4K HDR Video",
                Category = "Camera",
                Quantity = 3,
                QrUrl = "/qr/demo-camera2.png",
                LastUpdatedBy = "admin@example.com",
                LastUpdatedAt = timestamp
            },
            new Product
            {
                Id = Guid.NewGuid().ToString(),
                Name = "Nikon D850",
                Description = "45.7MP Full-Frame DSLR Camera, 4K UHD Video",
                Category = "Camera",
                Quantity = 2,
                QrUrl = "/qr/demo-camera3.png",
                LastUpdatedBy = "admin@example.com",
                LastUpdatedAt = timestamp
            }
        };

        foreach (var product in samples)
        {
            InMemoryProducts[product.Id] = product;
        }

        _seeded = true;
    }

    public async Task<IReadOnlyList<string>> GetAllCategoriesAsync()
    {
        // Get all products including placeholders for category listing
        IReadOnlyList<Product> allProducts;
        
        if (_useInMemory)
        {
            allProducts = await Task.FromResult(InMemoryProducts.Values
                .Where(p => !p.IsDeleted)
                .ToList());
        }
        else
        {
            QuerySnapshot snapshot = await _db!.Collection(CollectionName)
                .GetSnapshotAsync();
            
            allProducts = snapshot.Documents
                .Select(d => d.ConvertTo<Product>())
                .Where(p => !p.IsDeleted)
                .ToList();
        }
        
        return allProducts
            .Select(p => p.Category)
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Distinct()
            .OrderBy(c => c)
            .ToList();
    }

    public async Task UpdateCategoryAsync(string oldCategory, string newCategory, string updatedBy)
    {
        if (string.IsNullOrWhiteSpace(oldCategory) || string.IsNullOrWhiteSpace(newCategory))
            return;

        if (oldCategory.Equals(newCategory, StringComparison.OrdinalIgnoreCase))
            return;

        var products = await GetAllAsync();
        var productsToUpdate = products.Where(p => p.Category.Equals(oldCategory, StringComparison.OrdinalIgnoreCase)).ToList();

        foreach (var product in productsToUpdate)
        {
            product.Category = newCategory;
            product.LastUpdatedBy = updatedBy;
            product.LastUpdatedAt = Timestamp.GetCurrentTimestamp();
            
            // Update image URL if it was using default category image
            if (string.IsNullOrWhiteSpace(product.ImageUrl) || 
                product.ImageUrl == CategoryImageService.GetImageUrl(oldCategory))
            {
                product.ImageUrl = CategoryImageService.GetImageUrl(newCategory);
            }

            if (_useInMemory)
            {
                InMemoryProducts[product.Id] = product;
            }
            else
            {
                await _db!.Collection(CollectionName).Document(product.Id).UpdateAsync(new Dictionary<string, object>
                {
                    { "Category", newCategory },
                    { "LastUpdatedBy", updatedBy },
                    { "LastUpdatedAt", Timestamp.GetCurrentTimestamp() },
                    { "ImageUrl", product.ImageUrl }
                });
            }
        }
    }

    public async Task DeleteCategoryAsync(string category, string deletedBy)
    {
        if (string.IsNullOrWhiteSpace(category))
            return;

        var products = await GetAllAsync();
        var productsInCategory = products.Where(p => p.Category.Equals(category, StringComparison.OrdinalIgnoreCase)).ToList();

        // Move all products in this category to "Other" category
        foreach (var product in productsInCategory)
        {
            product.Category = "Other";
            product.LastUpdatedBy = deletedBy;
            product.LastUpdatedAt = Timestamp.GetCurrentTimestamp();
            
            // Update image URL to "Other" category image
            if (string.IsNullOrWhiteSpace(product.ImageUrl) || 
                product.ImageUrl == CategoryImageService.GetImageUrl(category))
            {
                product.ImageUrl = CategoryImageService.GetImageUrl("Other");
            }

            if (_useInMemory)
            {
                InMemoryProducts[product.Id] = product;
            }
            else
            {
                await _db!.Collection(CollectionName).Document(product.Id).UpdateAsync(new Dictionary<string, object>
                {
                    { "Category", "Other" },
                    { "LastUpdatedBy", deletedBy },
                    { "LastUpdatedAt", Timestamp.GetCurrentTimestamp() },
                    { "ImageUrl", product.ImageUrl }
                });
            }
        }
    }

    public async Task<IReadOnlyList<Product>> GetByCategoryAsync(string category)
    {
        var products = await GetAllAsync();
        return products.Where(p => p.Category.Equals(category, StringComparison.OrdinalIgnoreCase)).ToList();
    }
}

