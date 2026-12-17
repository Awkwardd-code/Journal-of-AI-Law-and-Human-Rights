using Journal.Core;

namespace Journal.IntegrationTests;

internal sealed class TestPrivateFileStorage : IPrivateFileStorage
{
    public byte[]? SavedContent { get; private set; }
    public string? SavedExtension { get; private set; }
    public string? DeletedKey { get; private set; }

    public async Task<string> SaveAsync(
        Stream content,
        string extension,
        CancellationToken cancellationToken = default)
    {
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        SavedContent = buffer.ToArray();
        SavedExtension = extension;
        return "test-private-cv" + extension;
    }

    public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken = default) =>
        Task.FromResult<Stream?>(SavedContent is null ? null : new MemoryStream(SavedContent, writable: false));

    public Task DeleteAsync(string storageKey, CancellationToken cancellationToken = default)
    {
        DeletedKey = storageKey;
        SavedContent = null;
        return Task.CompletedTask;
    }
}
