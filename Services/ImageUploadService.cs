using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.Versioning;

namespace NoSQlICTinventory.Services;

[SupportedOSPlatform("windows")]
public class ImageUploadService
{
    private readonly IWebHostEnvironment _environment;
    private const string ImagesDirectory = "images/products";
    private const int MaxImageWidth = 1024;
    private const int MaxImageHeight = 1024;
    private const int ThumbnailSize = 200;

    public ImageUploadService(IWebHostEnvironment environment)
    {
        _environment = environment;
    }

    public async Task<string> UploadImageAsync(IFormFile file, string productId)
    {
        if (file == null || file.Length == 0)
        {
            return string.Empty;
        }

        // Validate file type
        var allowedExtensions = new[] { ".jpg", ".jpeg", ".png", ".gif", ".webp" };
        var fileExtension = Path.GetExtension(file.FileName).ToLowerInvariant();
        
        if (!allowedExtensions.Contains(fileExtension))
        {
            throw new ArgumentException("Invalid file type. Only image files are allowed.");
        }

        // Validate file size (max 5MB)
        if (file.Length > 5 * 1024 * 1024)
        {
            throw new ArgumentException("File size exceeds 5MB limit.");
        }

        // Create directory if it doesn't exist
        string imagesPath = Path.Combine(_environment.WebRootPath, ImagesDirectory);
        if (!Directory.Exists(imagesPath))
        {
            Directory.CreateDirectory(imagesPath);
        }

        // Generate unique filename
        string fileName = $"product_{productId}_{Guid.NewGuid():N}{fileExtension}";
        string filePath = Path.Combine(imagesPath, fileName);

        // Read image from stream
        using (var memoryStream = new MemoryStream())
        {
            await file.CopyToAsync(memoryStream);
            memoryStream.Position = 0;

            // Load and resize image
            using (Bitmap originalImage = new Bitmap(memoryStream))
            {
                // Calculate new dimensions maintaining aspect ratio
                int newWidth = originalImage.Width;
                int newHeight = originalImage.Height;

                if (originalImage.Width > MaxImageWidth || originalImage.Height > MaxImageHeight)
                {
                    double ratioX = (double)MaxImageWidth / originalImage.Width;
                    double ratioY = (double)MaxImageHeight / originalImage.Height;
                    double ratio = Math.Min(ratioX, ratioY);

                    newWidth = (int)(originalImage.Width * ratio);
                    newHeight = (int)(originalImage.Height * ratio);
                }

                // Create resized image
                using (Bitmap resizedImage = new Bitmap(originalImage, newWidth, newHeight))
                {
                    // Save resized image
                    ImageFormat format = fileExtension switch
                    {
                        ".png" => ImageFormat.Png,
                        ".gif" => ImageFormat.Gif,
                        ".webp" => ImageFormat.Png, // WebP not directly supported, save as PNG
                        _ => ImageFormat.Jpeg
                    };

                    resizedImage.Save(filePath, format);
                }
            }
        }

        // Return URL path
        return $"/{ImagesDirectory}/{fileName}";
    }

    public void DeleteImage(string imageUrl)
    {
        if (string.IsNullOrEmpty(imageUrl) || !imageUrl.StartsWith($"/{ImagesDirectory}/"))
        {
            return;
        }

        string fileName = Path.GetFileName(imageUrl);
        string filePath = Path.Combine(_environment.WebRootPath, ImagesDirectory, fileName);
        
        if (File.Exists(filePath))
        {
            try
            {
                File.Delete(filePath);
            }
            catch
            {
                // Ignore deletion errors
            }
        }
    }
}

