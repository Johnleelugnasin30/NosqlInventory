using QRCoder;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.Versioning;

namespace NoSQlICTinventory.Services;

[SupportedOSPlatform("windows")]
public class QrCodeService
{
    private readonly IWebHostEnvironment _environment;
    private const string QrDirectory = "qr";

    public QrCodeService(IWebHostEnvironment environment)
    {
        _environment = environment;
    }

    public string GenerateQrCode(string productId, string qrData, string? productImageUrl = null, string productName = "", string productDescription = "")
    {
        // Create QR directory if it doesn't exist
        string qrPath = Path.Combine(_environment.WebRootPath, QrDirectory);
        if (!Directory.Exists(qrPath))
        {
            Directory.CreateDirectory(qrPath);
        }

        // If no QR data provided, use default URL
        if (string.IsNullOrWhiteSpace(qrData))
        {
            qrData = $"/User/ProductDetail/{productId}";
        }
        
        // Generate QR code with higher ECC level for better error correction when embedding image
        QRCodeGenerator qrGenerator = new QRCodeGenerator();
        QRCodeData qrCodeData = qrGenerator.CreateQrCode(qrData, QRCodeGenerator.ECCLevel.H);
        
        // Generate QR code as PNG bytes (larger size - 30 pixels per module)
        PngByteQRCode pngQrCode = new PngByteQRCode(qrCodeData);
        byte[] qrCodeBytes = pngQrCode.GetGraphic(30);
        
        // Convert PNG bytes to Bitmap for image embedding
        Bitmap qrBitmap;
        using (MemoryStream ms = new MemoryStream(qrCodeBytes))
        {
            qrBitmap = new Bitmap(ms);
        }
        
        // If product image exists, embed it in the center of QR code
        if (!string.IsNullOrEmpty(productImageUrl) && File.Exists(Path.Combine(_environment.WebRootPath, productImageUrl.TrimStart('/'))))
        {
            string imagePath = Path.Combine(_environment.WebRootPath, productImageUrl.TrimStart('/'));
            Bitmap productImage = new Bitmap(imagePath);
            
            try
            {
                // Resize product image to fit in QR code center (about 20% of QR code size)
                int qrSize = qrBitmap.Width;
                int iconSize = (int)(qrSize * 0.2); // 20% of QR code size
                
                Bitmap resizedImage = new Bitmap(productImage, new Size(iconSize, iconSize));
                
                try
                {
                    // Calculate center position for embedding image
                    int x = (qrBitmap.Width - iconSize) / 2;
                    int y = (qrBitmap.Height - iconSize) / 2;
                    
                    // Draw the product image in the center of QR code
                    using (Graphics g = Graphics.FromImage(qrBitmap))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                        g.DrawImage(resizedImage, x, y, iconSize, iconSize);
                    }
                }
                finally
                {
                    resizedImage.Dispose();
                }
            }
            finally
            {
                productImage.Dispose();
            }
        }
        
        // Save to file
        string fileName = $"qr_{productId}.png";
        string filePath = Path.Combine(qrPath, fileName);
        
        try
        {
            qrBitmap.Save(filePath, ImageFormat.Png);
        }
        finally
        {
            qrBitmap.Dispose();
            qrGenerator.Dispose();
        }
        
        // Return URL path
        return $"/{QrDirectory}/{fileName}";
    }

    public string GenerateBorrowRequestQrCode(string requestId, string productId, string productName, DateTime borrowDate, DateTime dueDate, string? productImageUrl = null)
    {
        // Create QR directory if it doesn't exist
        string qrPath = Path.Combine(_environment.WebRootPath, QrDirectory);
        if (!Directory.Exists(qrPath))
        {
            Directory.CreateDirectory(qrPath);
        }

        // Create QR data with borrow request information
        string qrData = $"Borrow Request ID: {requestId}\n" +
                       $"Product: {productName}\n" +
                       $"Product ID: {productId}\n" +
                       $"Borrow Date: {borrowDate:yyyy-MM-dd HH:mm}\n" +
                       $"Due Date: {dueDate:yyyy-MM-dd HH:mm}";
        
        // Generate QR code with higher ECC level
        QRCodeGenerator qrGenerator = new QRCodeGenerator();
        QRCodeData qrCodeData = qrGenerator.CreateQrCode(qrData, QRCodeGenerator.ECCLevel.H);
        
        // Generate QR code as PNG bytes
        PngByteQRCode pngQrCode = new PngByteQRCode(qrCodeData);
        byte[] qrCodeBytes = pngQrCode.GetGraphic(30);
        
        // Convert PNG bytes to Bitmap
        Bitmap qrBitmap;
        using (MemoryStream ms = new MemoryStream(qrCodeBytes))
        {
            qrBitmap = new Bitmap(ms);
        }
        
        // If product image exists, embed it in the center
        if (!string.IsNullOrEmpty(productImageUrl) && File.Exists(Path.Combine(_environment.WebRootPath, productImageUrl.TrimStart('/'))))
        {
            string imagePath = Path.Combine(_environment.WebRootPath, productImageUrl.TrimStart('/'));
            Bitmap productImage = new Bitmap(imagePath);
            
            try
            {
                int qrSize = qrBitmap.Width;
                int iconSize = (int)(qrSize * 0.2);
                
                Bitmap resizedImage = new Bitmap(productImage, new Size(iconSize, iconSize));
                
                try
                {
                    int x = (qrBitmap.Width - iconSize) / 2;
                    int y = (qrBitmap.Height - iconSize) / 2;
                    
                    using (Graphics g = Graphics.FromImage(qrBitmap))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                        g.DrawImage(resizedImage, x, y, iconSize, iconSize);
                    }
                }
                finally
                {
                    resizedImage.Dispose();
                }
            }
            finally
            {
                productImage.Dispose();
            }
        }
        
        // Save to file with request ID
        string fileName = $"borrow_{requestId}.png";
        string filePath = Path.Combine(qrPath, fileName);
        
        try
        {
            qrBitmap.Save(filePath, ImageFormat.Png);
        }
        finally
        {
            qrBitmap.Dispose();
            qrGenerator.Dispose();
        }
        
        // Return URL path
        return $"/{QrDirectory}/{fileName}";
    }

    public void DeleteQrCode(string qrUrl)
    {
        if (string.IsNullOrEmpty(qrUrl) || !qrUrl.StartsWith($"/{QrDirectory}/"))
        {
            return;
        }

        string fileName = Path.GetFileName(qrUrl);
        string filePath = Path.Combine(_environment.WebRootPath, QrDirectory, fileName);
        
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

