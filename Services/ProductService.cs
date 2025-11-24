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
            return await Task.FromResult(InMemoryProducts.Values.ToList());
        }

        QuerySnapshot snapshot = await _db!.Collection(CollectionName).GetSnapshotAsync();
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
        return snap.Exists ? snap.ConvertTo<Product>() : null;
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

        // Generate QR code if service is available
        if (_qrCodeService != null)
        {
            // Use provided QR data or default to product detail URL
            string qrData = string.IsNullOrWhiteSpace(product.QrData) 
                ? $"/User/ProductDetail/{product.Id}" 
                : product.QrData;
            
            product.QrUrl = _qrCodeService.GenerateQrCode(
                product.Id, 
                qrData, 
                product.ImageUrl, 
                product.Name, 
                product.Description
            );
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

        // Set category-based image URL if ImageUrl is empty
        if (string.IsNullOrWhiteSpace(product.ImageUrl))
        {
            product.ImageUrl = CategoryImageService.GetImageUrl(product.Category);
        }

        // Regenerate QR code with updated data/image
        if (_qrCodeService != null)
        {
            // Use provided QR data or default to product detail URL
            string qrData = string.IsNullOrWhiteSpace(product.QrData) 
                ? $"/User/ProductDetail/{product.Id}" 
                : product.QrData;
            
            product.QrUrl = _qrCodeService.GenerateQrCode(
                product.Id, 
                qrData, 
                product.ImageUrl, 
                product.Name, 
                product.Description
            );
        }

        if (_useInMemory)
        {
            InMemoryProducts[product.Id] = product;
            await Task.CompletedTask;
            return;
        }

        await _db!.Collection(CollectionName).Document(product.Id).SetAsync(product);
    }

    public async Task DeleteAsync(string id)
    {
        // Get product first to delete QR code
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
}

