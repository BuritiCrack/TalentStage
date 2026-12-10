using System.Text.RegularExpressions;

namespace LogisticoWebAPI.Backend.Helpers;

public sealed class LocalFileStorage(IWebHostEnvironment environment, IHttpContextAccessor contextAccessor) : IFileStorage
{
    public async Task<string> SaveFileAsync(byte[] content, string extention, string containerName)
    {
        ValidateSave(content, extention, containerName);
        var prefix = UrlPrefix(containerName);
        var directory = LocalDirectory(containerName);
        Directory.CreateDirectory(directory);
        var name = Guid.NewGuid().ToString("N") + extention;
        var path = Path.Combine(directory, name);
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, true);
        await stream.WriteAsync(content);
        return prefix + name;
    }

    public Task RemoveFileAsync(string path, string containerName)
    {
        ValidateContainer(containerName);
        var prefix = UrlPrefix(containerName);
        if (!Uri.TryCreate(path, UriKind.Absolute, out var uri) ||
            (uri.Scheme != "http" && uri.Scheme != "https"))
            throw new ArgumentException("Expected an absolute image URL.", nameof(path));

        // Azure and other origins are not owned by local storage; never delete them.
        if (uri.GetLeftPart(UriPartial.Authority) != new Uri(prefix).GetLeftPart(UriPartial.Authority))
            return Task.CompletedTask;

        var name = path.StartsWith(prefix, StringComparison.Ordinal) ? path[prefix.Length..] : "";
        if (!Regex.IsMatch(name, @"\A[0-9a-f]{32}\.(jpg|png)\z"))
            throw new ArgumentException("The URL is not a local image in this container.", nameof(path));

        var directory = LocalDirectory(containerName);
        var file = Path.Combine(directory, name);
        RejectLink(file);
        if (Directory.Exists(directory))
            File.Delete(file);
        return Task.CompletedTask;
    }

    public async Task<string> EditFileAsync(byte[] content, string extention, string containerName, string path)
    {
        // Validate before the interface's delete-then-save sequence to avoid destructive invalid edits.
        ValidateSave(content, extention, containerName);
        _ = UrlPrefix(containerName);
        _ = LocalDirectory(containerName);
        if (path is not null)
            await RemoveFileAsync(path, containerName);
        return await SaveFileAsync(content, extention, containerName);
    }

    private static void ValidateSave(byte[] content, string extension, string container)
    {
        ArgumentNullException.ThrowIfNull(content);
        ValidateContainer(container);
        if (extension is not (".jpg" or ".png"))
            throw new ArgumentException("Only .jpg and .png extensions are supported.", nameof(extension));
    }

    private static void ValidateContainer(string container)
    {
        // Lowercase single directory names also exclude Windows reserved device names.
        if (container is null || !Regex.IsMatch(container, @"\A[a-z][a-z0-9-]{0,62}\z") ||
            Regex.IsMatch(container, @"\A(con|prn|aux|nul|com[0-9]|lpt[0-9])\z"))
            throw new ArgumentException("Invalid storage container.", nameof(container));
    }

    private string UrlPrefix(string container)
    {
        var request = contextAccessor.HttpContext?.Request
            ?? throw new InvalidOperationException("Local storage requires an HTTP request.");
        if ((request.Scheme != "http" && request.Scheme != "https") || !request.Host.HasValue)
            throw new InvalidOperationException("Local storage requires an HTTP(S) request host.");
        return $"{request.Scheme}://{request.Host}{request.PathBase.ToUriComponent()}/uploads/{container}/";
    }

    private string LocalDirectory(string container)
    {
        var webRoot = Path.GetFullPath(environment.WebRootPath);
        var uploads = Path.Combine(webRoot, "uploads");
        var directory = Path.Combine(uploads, container);
        // Do not follow pre-existing symlinks/junctions outside the storage tree.
        RejectLink(webRoot);
        RejectLink(uploads);
        RejectLink(directory);
        return directory;
    }

    private static void RejectLink(string path)
    {
        if ((File.Exists(path) || Directory.Exists(path)) &&
            (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Storage paths must not be symbolic links or junctions.");
    }
}
