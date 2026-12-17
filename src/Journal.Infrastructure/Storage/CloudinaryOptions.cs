namespace Journal.Infrastructure.Storage;

public sealed class CloudinaryOptions
{
    public const string SectionName = "Cloudinary";

    public string CloudName { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string ApiSecret { get; set; } = "";
    public string ProfileImageFolder { get; set; } = "journal/profile-images";
    public long MaximumImageSizeBytes { get; set; } = 5 * 1024 * 1024;
    public int MaximumImageWidth { get; set; } = 6000;
    public int MaximumImageHeight { get; set; } = 6000;
    public long MaximumImagePixels { get; set; } = 24_000_000;
}
