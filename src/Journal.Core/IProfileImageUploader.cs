namespace Journal.Core;

public interface IProfileImageUploader
{
    Task<ImageAsset> UploadAsync(
        Stream image,
        string mediaType,
        string folder,
        CancellationToken cancellationToken = default);

    Task DeleteAsync(
        string publicId,
        CancellationToken cancellationToken = default);
}
