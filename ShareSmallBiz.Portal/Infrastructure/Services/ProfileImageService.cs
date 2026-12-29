using System.IO;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using SkiaSharp;

namespace ShareSmallBiz.Portal.Infrastructure.Services;

/// <summary>
/// Service for optimizing profile images and creating different sized versions
/// </summary>
public class ProfileImageService
{
    private const int MainImageSize = 400;

    /// <summary>Largest picture accepted, in bytes. Leaves room for the rest of a 10 MB form.</summary>
    public const int MaxUploadBytes = 8 * 1024 * 1024;

    /// <summary>A picture address that is safe to show: https, or a path on this site. Otherwise null.</summary>
    public static string? CleanAddress(string? address)
    {
        address = address?.Trim();
        if (string.IsNullOrEmpty(address))
            return null;
        if (address[0] == '/')
            return address.Length > 1 && address[1] is not ('/' or '\\') ? address : null;
        return Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? address : null;
    }
    
    private readonly ILogger<ProfileImageService> _logger;
    private readonly IWebHostEnvironment _environment;
    
    public ProfileImageService(
        ILogger<ProfileImageService> logger,
        IWebHostEnvironment environment)
    {
        _logger = logger;
        _environment = environment;
    }
    
    /// <summary>
    /// Processes a profile image, optimizing it and creating different sized versions
    /// </summary>
    /// <param name="imageFile">The uploaded image file</param>
    /// <param name="userId">The user ID for file naming</param>
    /// <returns>A tuple with the main image URL and a dictionary of different sized versions</returns>
    public async Task<(string MainImageUrl, Dictionary<string, string> Versions)> ProcessProfileImageAsync(IFormFile imageFile, string userId)
    {
        try
        {
            if (imageFile == null || imageFile.Length == 0)
            {
                _logger.LogWarning("No image file provided for processing");
                return (null, new Dictionary<string, string>());
            }
            
            // Create directory if it doesn't exist
            var profileImagesDirectory = Path.Combine(_environment.WebRootPath, "images", "profiles");
            if (!Directory.Exists(profileImagesDirectory))
            {
                Directory.CreateDirectory(profileImagesDirectory);
            }
            
            // Create versions directory
            var versionsDirectory = Path.Combine(profileImagesDirectory, "versions");
            if (!Directory.Exists(versionsDirectory))
            {
                Directory.CreateDirectory(versionsDirectory);
            }
            
            // Sanitize user ID for filenames
            var safeUserId = userId.Replace("-", "").Substring(0, Math.Min(userId.Length, 10));
            
            // Create a timestamp to ensure uniqueness and prevent caching issues
            var timestamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss");
            
            // Main image filename
            var mainFilename = $"{safeUserId}_{timestamp}.jpg";
            var mainImagePath = Path.Combine(profileImagesDirectory, mainFilename);
            
            // Crop to a centered square, resize to 400x400 and save the main image
            using var mainImage = await LoadSquareImageAsync(imageFile, MainImageSize);
            await SaveJpegAsync(mainImage, mainImagePath, quality: 80); // Good balance of quality and size
            
            // Create and save different sized versions
            var versions = new Dictionary<string, string>
            {
                { "small", await CreateVersionAsync(mainImage, versionsDirectory, safeUserId, timestamp, 50) },
                { "medium", await CreateVersionAsync(mainImage, versionsDirectory, safeUserId, timestamp, 150) },
                { "large", await CreateVersionAsync(mainImage, versionsDirectory, safeUserId, timestamp, 300) }
            };
            
            // Generate URLs
            var mainImageUrl = $"/images/profiles/{mainFilename}";
            var versionUrls = versions.ToDictionary(
                kv => kv.Key,
                kv => $"/images/profiles/versions/{kv.Value}"
            );
            
            _logger.LogInformation("Successfully processed profile image for user {UserId}", userId);
            
            return (mainImageUrl, versionUrls);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing profile image for user {UserId}", userId);
            return (null, new Dictionary<string, string>());
        }
    }
    
    /// <summary>
    /// Creates a resized version of the profile image
    /// </summary>
    private static async Task<string> CreateVersionAsync(SKImage source, string outputDirectory, string safeUserId, string timestamp, int size)
    {
        var filename = $"{safeUserId}_{timestamp}_{size}.jpg";
        var outputPath = Path.Combine(outputDirectory, filename);
        
        using var resized = DrawSquare(source, SKRect.Create(source.Width, source.Height), size, SKMatrix.Identity);
        await SaveJpegAsync(resized, outputPath, quality: size < 100 ? 70 : 75); // Lower quality for smaller images is acceptable
        
        return filename;
    }
    
    /// <summary>
    /// Decodes an upload, crops it to a centered square, resizes it and turns it upright
    /// </summary>
    private static async Task<SKImage> LoadSquareImageAsync(IFormFile imageFile, int size)
    {
        using var buffer = new MemoryStream();
        await imageFile.CopyToAsync(buffer);
        
        using var data = SKData.CreateCopy(buffer.ToArray());
        using var codec = SKCodec.Create(data) ?? throw new InvalidDataException("The file is not a supported image.");
        using var bitmap = SKBitmap.Decode(codec) ?? throw new InvalidDataException("The image could not be decoded.");
        using var image = SKImage.FromBitmap(bitmap);
        
        var side = Math.Min(image.Width, image.Height);
        var crop = SKRect.Create((image.Width - side) / 2, (image.Height - side) / 2, side, side);
        
        return DrawSquare(image, crop, size, GetUprightMatrix(codec.EncodedOrigin, size));
    }
    
    /// <summary>
    /// Draws part of an image onto a white square, since JPEG has no transparency
    /// </summary>
    private static SKImage DrawSquare(SKImage source, SKRect sourceArea, int size, SKMatrix matrix)
    {
        using var colorSpace = SKColorSpace.CreateSrgb();
        using var surface = SKSurface.Create(new SKImageInfo(size, size, SKColorType.Rgba8888, SKAlphaType.Premul, colorSpace))
            ?? throw new InvalidOperationException("Could not create the image surface.");
        
        surface.Canvas.Clear(SKColors.White);
        surface.Canvas.SetMatrix(matrix);
        surface.Canvas.DrawImage(source, sourceArea, SKRect.Create(size, size), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        return surface.Snapshot();
    }
    
    /// <summary>
    /// Maps the EXIF orientation of a square image to an upright one. The saved JPEG has no EXIF data,
    /// so without this, phone photos would appear sideways.
    /// </summary>
    private static SKMatrix GetUprightMatrix(SKEncodedOrigin origin, int size) => origin switch
    {
        SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, size, 0, 1, 0, 0, 0, 1),
        SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, size, 0, -1, size, 0, 0, 1),
        SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, size, 0, 0, 1),
        SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightTop => new SKMatrix(0, -1, size, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, size, -1, 0, size, 0, 0, 1),
        SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, size, 0, 0, 1),
        _ => SKMatrix.Identity
    };
    
    private static async Task SaveJpegAsync(SKImage image, string path, int quality)
    {
        using var encoded = image.Encode(SKEncodedImageFormat.Jpeg, quality)
            ?? throw new InvalidOperationException("The image could not be encoded.");
        await File.WriteAllBytesAsync(path, encoded.ToArray());
    }
}
