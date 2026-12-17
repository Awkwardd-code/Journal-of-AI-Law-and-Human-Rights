using Journal.Infrastructure.Storage;
using Microsoft.Extensions.Options;

namespace Journal.UnitTests;

public sealed class LocalPrivateFileStorageTests
{
    [Fact]
    public async Task SaveUsesOpaqueKeyAndCanReadPrivateContent()
    {
        var root = Path.Combine(Path.GetTempPath(), "journal-private-storage-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var storage = CreateStorage(root);
            await using var input = new MemoryStream([1, 2, 3, 4]);

            var key = await storage.SaveAsync(input, ".PDF");

            Assert.Matches("^[a-f0-9]{32}\\.pdf$", key);
            await using var output = await storage.OpenReadAsync(key)
                ?? throw new InvalidOperationException("The saved private file could not be opened.");
            var content = new byte[4];
            var bytesRead = await output.ReadAsync(content);
            Assert.Equal(4, bytesRead);
            Assert.Equal(new byte[] { 1, 2, 3, 4 }, content);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public async Task OpenReadRejectsPathTraversalKeys()
    {
        var root = Path.Combine(Path.GetTempPath(), "journal-private-storage-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var storage = CreateStorage(root);

            await Assert.ThrowsAsync<ArgumentException>(() => storage.OpenReadAsync("..\\outside.pdf"));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    private static LocalPrivateFileStorage CreateStorage(string root) =>
        new(Options.Create(new PrivateFileStorageOptions { PrivateRoot = root }));
}
