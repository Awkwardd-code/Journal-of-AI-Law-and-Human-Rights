namespace Journal.Core;

public sealed class ImageAsset
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string PublicId { get; set; } = "";
    public string? AssetId { get; set; }
    public string SecureUrl { get; set; } = "";
    public string Format { get; set; } = "";
    public string ResourceType { get; set; } = "image";
    public int Width { get; set; }
    public int Height { get; set; }
    public long FileSize { get; set; }
    public string Folder { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
}
