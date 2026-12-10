using LogisticoWebAPI.Backend.Helpers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace LogisticoWebAPI.Test;

[TestClass]
public class LocalFileStorageTests
{
    private string root = null!;
    private WebApplication app = null!;
    private IHttpContextAccessor accessor = null!;
    private IFileStorage storage = null!;
    private IServiceScope scope = null!;
    private static readonly byte[] Bytes = [1, 2, 3, 4];

    [TestInitialize]
    public void Initialize()
    {
        root = Path.Combine(Path.GetTempPath(), "local-storage-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = root, EnvironmentName = Environments.Development,
            Args = Array.Empty<string>()
        });
        LogisticoWebAPI.Backend.Program.ConfigureFileStorage(builder);
        app = builder.Build();
        accessor = app.Services.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = new DefaultHttpContext();
        accessor.HttpContext.Request.Scheme = "https";
        accessor.HttpContext.Request.Host = new HostString("localhost", 7172);
        accessor.HttpContext.Request.PathBase = "/api-base";
        scope = app.Services.CreateScope();
        storage = scope.ServiceProvider.GetRequiredService<IFileStorage>();
    }

    [TestCleanup]
    public async Task Cleanup()
    {
        accessor.HttpContext = null;
        scope?.Dispose();
        await app.DisposeAsync();
        Directory.Delete(root, true);
    }

    [TestMethod]
    public async Task SaveEditRemovePreservesBytesAndAbsoluteUrls()
    {
        Assert.IsInstanceOfType<LocalFileStorage>(storage);
        await storage.RemoveFileAsync("https://localhost:7172/api-base/uploads/absent/" + Guid.NewGuid().ToString("N") + ".jpg", "absent");
        var url = await storage.SaveFileAsync(Bytes, ".jpg", "users");
        StringAssert.StartsWith(url, "https://localhost:7172/api-base/uploads/users/");
        var name = url.Split('/').Last();
        Assert.IsTrue(Guid.TryParseExact(Path.GetFileNameWithoutExtension(name), "N", out _));
        CollectionAssert.AreEqual(Bytes, ReadUrl(url));
        var second = await storage.SaveFileAsync(Bytes, ".jpg", "users");
        Assert.AreNotEqual(url, second);
        var edited = await storage.EditFileAsync([9, 8], ".png", "users", url);
        Assert.IsFalse(File.Exists(DiskPath(url)));
        CollectionAssert.AreEqual(new byte[] { 9, 8 }, ReadUrl(edited));
        await storage.RemoveFileAsync(edited, "users");
        await storage.RemoveFileAsync(edited, "users");
        CollectionAssert.AreEqual(Bytes, ReadUrl(second));
    }

    [TestMethod]
    public async Task InvalidSaveAndEditLeaveExistingDataUntouched()
    {
        var url = await storage.SaveFileAsync(Bytes, ".jpg", "users");
        foreach (var container in new[] { "../users", "", "/users", "a/b", "a\\b", "CON", "users.", "users:foo" })
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => storage.SaveFileAsync(Bytes, ".jpg", container));
        foreach (var extension in new[] { ".svg", ".html", "jpg", ".jpg/../x", ".png.exe", ".JPG" })
        {
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => storage.SaveFileAsync(Bytes, extension, "users"));
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => storage.EditFileAsync(Bytes, extension, "users", url));
        }
        await Assert.ThrowsExceptionAsync<ArgumentNullException>(() => storage.SaveFileAsync(null!, ".jpg", "users"));
        accessor.HttpContext = null;
        await Assert.ThrowsExceptionAsync<InvalidOperationException>(() => storage.SaveFileAsync(Bytes, ".jpg", "users"));
        CollectionAssert.AreEqual(Bytes, ReadUrl(url));
        Assert.AreEqual(1, Directory.GetFiles(Path.Combine(root, "wwwroot"), "*", SearchOption.AllDirectories).Length);
    }

    [TestMethod]
    public async Task UnsafeRemovalCannotDeleteOtherFilesAndAzureReferencesAreIgnored()
    {
        var url = await storage.SaveFileAsync(Bytes, ".jpg", "users");
        var other = await storage.SaveFileAsync(Bytes, ".png", "events");
        var unrelated = Path.Combine(root, "keep.jpg");
        File.WriteAllBytes(unrelated, Bytes);
        foreach (var path in new[] { unrelated, "../keep.jpg", "/uploads/users/../keep.jpg", url + "?x=1", url + "#x", url.Replace("/users/", "/events/"), url.Replace("/uploads/", "/uploads/users/../"), url.Replace("/uploads/", "/%75ploads/"), other })
            await Assert.ThrowsExceptionAsync<ArgumentException>(() => storage.RemoveFileAsync(path, "users"));
        await storage.RemoveFileAsync(url.Replace("localhost:7172", "account.blob.core.windows.net"), "users");
        var replacement = await storage.EditFileAsync(Bytes, ".jpg", "users", "https://account.blob.core.windows.net/users/old.jpg");
        CollectionAssert.AreEqual(Bytes, ReadUrl(replacement));
        CollectionAssert.AreEqual(Bytes, ReadUrl(url));
        CollectionAssert.AreEqual(Bytes, ReadUrl(other));
        CollectionAssert.AreEqual(Bytes, File.ReadAllBytes(unrelated));
    }

    [TestMethod]
    public async Task FreshWebRootIsPubliclyServedWithoutDatabaseStartup()
    {
        app.UsePathBase("/api-base");
        app.UseStaticFiles();
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();
        var origin = new Uri(app.Urls.Single());
        accessor.HttpContext!.Request.Scheme = origin.Scheme;
        accessor.HttpContext.Request.Host = HostString.FromUriComponent(origin);
        var url = await storage.SaveFileAsync(Bytes, ".png", "qrcodes");
        using var client = new HttpClient();
        using var response = await client.GetAsync(url);
        Assert.AreEqual(System.Net.HttpStatusCode.OK, response.StatusCode);
        Assert.AreEqual("image/png", response.Content.Headers.ContentType?.MediaType);
        CollectionAssert.AreEqual(Bytes, await response.Content.ReadAsByteArrayAsync());
        await app.StopAsync();
    }

    [TestMethod]
    public async Task LinkedContainerCannotWriteOrDeleteOutsideUploads()
    {
        var outside = Path.Combine(root, "outside-uploads");
        Directory.CreateDirectory(outside);
        var name = Guid.NewGuid().ToString("N") + ".jpg";
        var sentinel = Path.Combine(outside, name);
        await File.WriteAllBytesAsync(sentinel, Bytes);
        var uploads = Path.Combine(root, "wwwroot", "uploads");
        Directory.CreateDirectory(uploads);
        var link = Path.Combine(uploads, "users");
        try
        {
            Directory.CreateSymbolicLink(link, outside);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
        {
            Assert.Inconclusive("Directory symbolic links are unavailable: " + ex.Message);
            return;
        }

        try
        {
            await Assert.ThrowsExceptionAsync<IOException>(() => storage.SaveFileAsync(Bytes, ".jpg", "users"));
            await Assert.ThrowsExceptionAsync<IOException>(() => storage.RemoveFileAsync(
                "https://localhost:7172/api-base/uploads/users/" + name, "users"));
            CollectionAssert.AreEqual(Bytes, await File.ReadAllBytesAsync(sentinel));
            Assert.AreEqual(1, Directory.GetFiles(outside).Length);
        }
        finally
        {
            Directory.Delete(link);
        }
    }

    [DataTestMethod]
    [DataRow("Production")]
    [DataRow("Staging")]
    public void NonDevelopmentStillRequiresAzureConfiguration(string environment)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = root, EnvironmentName = environment });
        builder.Configuration["ConnectionStrings:AzureStorage"] = null;
        // The registration method reads configuration only; Main retains the environment override.
        Assert.ThrowsException<InvalidOperationException>(() => LogisticoWebAPI.Backend.Program.ConfigureFileStorage(builder));
        builder.Configuration["ConnectionStrings:AzureStorage"] = "UseDevelopmentStorage=true";
        LogisticoWebAPI.Backend.Program.ConfigureFileStorage(builder);
        using var provider = builder.Services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.IsInstanceOfType<LogisticoWebAPI.Backend.Helpers.FileStorage>(scope.ServiceProvider.GetRequiredService<IFileStorage>());
    }

    private string DiskPath(string url) => Path.Combine(root, "wwwroot", "uploads", url.Split('/')[^2], url.Split('/')[^1]);
    private byte[] ReadUrl(string url) => File.ReadAllBytes(DiskPath(url));
}
