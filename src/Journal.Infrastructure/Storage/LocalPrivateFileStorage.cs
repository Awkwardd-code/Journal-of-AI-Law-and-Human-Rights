using Journal.Core;
using Microsoft.Extensions.Options;

namespace Journal.Infrastructure.Storage;

public sealed class LocalPrivateFileStorage : IPrivateFileStorage
{
    private readonly string _rootPath;

    public LocalPrivateFileStorage(IOptions<PrivateFileStorageOptions> options)
    {
        _rootPath = Path.GetFullPath(options.Value.PrivateRoot);
        Directory.CreateDirectory(_rootPath);
    }

    public async Task<string> SaveAsync(
        Stream content,
        string extension,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        extension = extension.ToLowerInvariant();
        if (extension is not (".pdf" or ".doc" or ".docx"))
        {
            throw new ArgumentException("This manuscript file type is not supported.", nameof(extension));
        }

        var storageKey = $"{Guid.NewGuid():N}{extension}";
        var path = GetPath(storageKey);
        try
        {
            await using var target = new FileStream(
                path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
            await content.CopyToAsync(target, cancellationToken);
            return storageKey;
        }
        catch
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }

            throw;
        }
    }

    public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = GetPath(storageKey);
        Stream? stream = File.Exists(path)
            ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true)
            : null;
        return Task.FromResult(stream);
    }

    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = GetPath(storageKey);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    private string GetPath(string storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey) ||
            storageKey.Length > 40 ||
            storageKey.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            !storageKey.All(character => char.IsAsciiLetterOrDigit(character) || character == '.'))
        {
            throw new ArgumentException("The private file key is invalid.", nameof(storageKey));
        }

        var path = Path.GetFullPath(Path.Combine(_rootPath, storageKey));
        if (!path.StartsWith(_rootPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The private file key is invalid.", nameof(storageKey));
        }

        return path;
    }
}
