using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using ShareSmallBiz.Portal.Areas.Media.Models;
using ShareSmallBiz.Portal.Areas.Media.Services;
using ShareSmallBiz.Portal.Data.Enums;
using ShareSmallBiz.Portal.Infrastructure.Configuration;
using SkiaSharp;

namespace ShareSmallBiz.Tests;

/// <summary>The database keeps the full path of an upload, so pictures have to survive a move of the media folder.</summary>
[TestClass]
public class MovedMediaTests
{
    private const string FileName = "5d3c0c1e-6a53-4d0f-9c55-0d6a5a2f7b11_logo.png";
    private const string OldPath = @"C:\no-such-folder\media\" + FileName;
    private string _root = string.Empty;

    [TestInitialize]
    public void Setup() => _root = Directory.CreateTempSubdirectory("ssb-media-").FullName;

    [TestCleanup]
    public void Cleanup() => Directory.Delete(_root, recursive: true);

    private StorageProviderService CreateService(string? uploadPath = null) => new(
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MediaStorage:RootPath"] = _root,
            ["MediaStorage:UploadPath"] = uploadPath
        }).Build(),
        NullLogger<StorageProviderService>.Instance,
        Mock.Of<IWebHostEnvironment>(),
        Options.Create(new MediaStorageOptions()));

    private string Save(string folder)
    {
        var path = Path.Combine(Directory.CreateDirectory(Path.Combine(_root, folder)).FullName, FileName);
        using var bitmap = new SKBitmap(20, 10);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    private static MediaModel Picture(string url) =>
        new() { Url = url, FileName = FileName, MediaType = MediaType.Image, StorageProvider = StorageProviderNames.LocalStorage };

    [TestMethod]
    [DataRow("uploads")]
    [DataRow("profiles")]
    [DataRow("")]
    [DataRow("elsewhere")]
    public async Task MovedPicture_IsFoundByName(string folder)
    {
        var path = Save(folder);
        var service = CreateService(folder == "elsewhere" ? Path.Combine(_root, folder) : null);

        Assert.AreEqual(path, service.FindLocalFile(OldPath));
        await using var picture = await service.GetFileStreamAsync(Picture(OldPath));
        await using var thumbnail = await service.GetThumbnailStreamAsync(Picture(OldPath), 8, 8);
        Assert.AreEqual(new FileInfo(path).Length, picture.Length);
        using var decoded = SKBitmap.Decode(thumbnail);
        Assert.AreEqual(8, decoded.Width);
    }

    [TestMethod]
    public void StoredPath_IsUsedWhenItStillExists()
    {
        var stored = Save("custom");
        Save("uploads");

        Assert.AreEqual(stored, CreateService().FindLocalFile(stored));
    }

    [TestMethod]
    [DataRow(OldPath)]
    [DataRow("")]
    [DataRow(null)]
    [DataRow(@"C:\no-such-folder\..")]
    [DataRow(@"C:\no-such-folder\")]
    public void MissingPicture_IsNotFound(string? storedPath) => Assert.IsNull(CreateService().FindLocalFile(storedPath));

    [TestMethod]
    public async Task MissingPicture_FailsAsAMissingFile()
    {
        await Assert.ThrowsExactlyAsync<FileNotFoundException>(() => CreateService().GetFileStreamAsync(Picture(OldPath)));
        await Assert.ThrowsExactlyAsync<FileNotFoundException>(() => CreateService().GetThumbnailStreamAsync(Picture(OldPath)));
    }

    [TestMethod]
    public async Task DeletingAMovedPicture_DeletesItsFile()
    {
        var path = Save("uploads");

        await CreateService().DeleteFileAsync(Picture(OldPath));

        Assert.IsFalse(File.Exists(path));
    }
}
