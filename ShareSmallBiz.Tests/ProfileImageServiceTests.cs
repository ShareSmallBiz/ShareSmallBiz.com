using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using ShareSmallBiz.Portal.Infrastructure.Services;
using SkiaSharp;

namespace ShareSmallBiz.Tests;

[TestClass]
public class ProfileImageServiceTests
{
    private const string UserId = "0a1b2c3d-0000-0000-0000-000000000000";
    private string _webRoot = string.Empty;

    [TestInitialize]
    public void Setup() => _webRoot = Directory.CreateTempSubdirectory("ssb-profile-").FullName;

    [TestCleanup]
    public void Cleanup() => Directory.Delete(_webRoot, recursive: true);

    private async Task<(string? MainImageUrl, Dictionary<string, string> Versions)> ProcessAsync(byte[] content)
    {
        var environment = new Mock<IWebHostEnvironment>();
        environment.Setup(e => e.WebRootPath).Returns(_webRoot);
        var service = new ProfileImageService(NullLogger<ProfileImageService>.Instance, environment.Object);
        return await service.ProcessProfileImageAsync(new FormFile(new MemoryStream(content), 0, content.Length, "file", "upload"), UserId);
    }

    [TestMethod]
    [DataRow(" https://example.com/logo.png ", "https://example.com/logo.png")]
    [DataRow("/Media/41", "/Media/41")]
    [DataRow("http://example.com/logo.png", null)]
    [DataRow("//example.com/logo.png", null)]
    [DataRow("/\\example.com/logo.png", null)]
    [DataRow("javascript:alert(1)", null)]
    [DataRow("example.com/logo.png", null)]
    [DataRow("  ", null)]
    public void CleanAddress_AllowsOnlySafePictures(string typed, string? expected) =>
        Assert.AreEqual(expected, ProfileImageService.CleanAddress(typed));

    private SKBitmap Open(string url) => SKBitmap.Decode(Path.Combine(_webRoot, url.TrimStart('/')));

    private static byte[] Draw(int width, int height, SKEncodedImageFormat format, Action<SKCanvas> draw)
    {
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        surface.Canvas.Clear(SKColors.Transparent);
        draw(surface.Canvas);
        using var image = surface.Snapshot();
        return image.Encode(format, 95).ToArray();
    }

    private static void Fill(SKCanvas canvas, SKColor color, float x, float y, float width, float height)
    {
        using var paint = new SKPaint { Color = color };
        canvas.DrawRect(x, y, width, height, paint);
    }

    private static void AssertColor(SKColor expected, SKColor actual)
    {
        var difference = Math.Max(Math.Abs(expected.Red - actual.Red),
            Math.Max(Math.Abs(expected.Green - actual.Green), Math.Abs(expected.Blue - actual.Blue)));
        Assert.IsLessThanOrEqualTo(12, difference, $"Expected about {expected}, got {actual}");
    }

    /// <summary>Adds an EXIF block holding only the orientation tag, as a phone camera would.</summary>
    private static byte[] WithOrientation(byte[] jpeg, byte orientation)
    {
        byte[] exif =
        [
            0xFF, 0xE1, 0x00, 0x22, (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0,
            (byte)'M', (byte)'M', 0, 0x2A, 0, 0, 0, 8,
            0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, orientation, 0, 0,
            0, 0, 0, 0
        ];
        return [.. jpeg[..2], .. exif, .. jpeg[2..]];
    }

    [TestMethod]
    [DataRow(SKEncodedImageFormat.Jpeg)]
    [DataRow(SKEncodedImageFormat.Png)]
    [DataRow(SKEncodedImageFormat.Webp)]
    public async Task WideImage_IsCroppedToCenter_AndSavedAtEverySize(SKEncodedImageFormat format)
    {
        // Blue center square with red on both sides; the red must be cropped away
        var upload = Draw(1200, 600, format, c =>
        {
            Fill(c, SKColors.Red, 0, 0, 1200, 600);
            Fill(c, SKColors.Blue, 300, 0, 600, 600);
        });

        var (mainUrl, versions) = await ProcessAsync(upload);

        Assert.IsNotNull(mainUrl);
        foreach (var (url, size) in new[] { (mainUrl, 400), (versions["small"], 50), (versions["medium"], 150), (versions["large"], 300) })
        {
            using var saved = Open(url);
            Assert.AreEqual(size, saved.Width);
            Assert.AreEqual(size, saved.Height);
            AssertColor(SKColors.Blue, saved.GetPixel(size / 2, size / 2));
            AssertColor(SKColors.Blue, saved.GetPixel(size / 10, size / 2));
            AssertColor(SKColors.Blue, saved.GetPixel(size - size / 10, size / 2));
        }
    }

    [TestMethod]
    [DataRow((byte)1, 0, 1, 2, 3)]
    [DataRow((byte)2, 1, 0, 3, 2)]
    [DataRow((byte)3, 3, 2, 1, 0)]
    [DataRow((byte)4, 2, 3, 0, 1)]
    [DataRow((byte)5, 0, 2, 1, 3)]
    [DataRow((byte)6, 2, 0, 3, 1)]
    [DataRow((byte)7, 3, 1, 2, 0)]
    [DataRow((byte)8, 1, 3, 0, 2)]
    public async Task ExifOrientation_IsAppliedToPixels(byte orientation, int topLeft, int topRight, int bottomLeft, int bottomRight)
    {
        // Stored quadrants: 0 = top left, 1 = top right, 2 = bottom left, 3 = bottom right
        SKColor[] colors = [SKColors.Red, SKColors.Blue, SKColors.White, SKColors.Black];
        var jpeg = Draw(400, 400, SKEncodedImageFormat.Jpeg, c =>
        {
            for (var i = 0; i < 4; i++)
                Fill(c, colors[i], i % 2 * 200, i / 2 * 200, 200, 200);
        });

        var (mainUrl, _) = await ProcessAsync(WithOrientation(jpeg, orientation));

        Assert.IsNotNull(mainUrl);
        using var saved = Open(mainUrl);
        AssertColor(colors[topLeft], saved.GetPixel(100, 100));
        AssertColor(colors[topRight], saved.GetPixel(300, 100));
        AssertColor(colors[bottomLeft], saved.GetPixel(100, 300));
        AssertColor(colors[bottomRight], saved.GetPixel(300, 300));
    }

    [TestMethod]
    public async Task TransparentAreas_BecomeWhite()
    {
        var (mainUrl, _) = await ProcessAsync(Draw(100, 100, SKEncodedImageFormat.Png, _ => { }));

        Assert.IsNotNull(mainUrl);
        using var saved = Open(mainUrl);
        AssertColor(SKColors.White, saved.GetPixel(200, 200));
    }

    [TestMethod]
    public async Task FileThatIsNotAnImage_IsRejected()
    {
        var (mainUrl, versions) = await ProcessAsync("not an image"u8.ToArray());

        Assert.IsNull(mainUrl);
        Assert.IsEmpty(versions);
    }
}
