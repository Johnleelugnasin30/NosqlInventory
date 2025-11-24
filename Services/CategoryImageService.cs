namespace NoSQlICTinventory.Services;

public class CategoryImageService
{
    // Category-based default image URLs using placeholder images
    // Using placeholder.com service for reliable image display
    private static readonly Dictionary<string, string> CategoryImages = new()
    {
        { "Laptop", "https://images.unsplash.com/photo-1496181133206-80ce9b88a853?w=400&h=300&fit=crop" },
        { "Desktop", "https://images.unsplash.com/photo-1527864550417-7fd91fc51a46?w=400&h=300&fit=crop" },
        { "Camera", "https://images.unsplash.com/photo-1516035069371-29a1b244cc32?w=400&h=300&fit=crop" },
        { "Printer", "https://images.unsplash.com/photo-1611224923853-80b023f02d71?w=400&h=300&fit=crop" },
        { "Monitor", "https://images.unsplash.com/photo-1527443224154-c4a3942d3acf?w=400&h=300&fit=crop" },
        { "Other", "https://images.unsplash.com/photo-1563013544-6ae67c8e4e5a?w=400&h=300&fit=crop" }
    };

    public static string GetImageUrl(string category)
    {
        if (string.IsNullOrWhiteSpace(category))
            return CategoryImages["Other"];
        
        return CategoryImages.TryGetValue(category, out var url) 
            ? url 
            : CategoryImages["Other"];
    }
}

