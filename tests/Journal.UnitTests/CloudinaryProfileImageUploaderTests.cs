using System.Net;
using System.Security.Cryptography;
using System.Text;
using Journal.Infrastructure.Storage;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Journal.UnitTests;

public sealed class CloudinaryProfileImageUploaderTests
{
    [Fact]
    public async Task UploadUsesSignedRequestAndReturnsCloudinaryMetadata()
    {
        var handler = new RecordingCloudinaryHandler();
        using var httpClient = new HttpClient(handler);
        var uploader = CreateUploader(httpClient);
        using var image = new MemoryStream(ValidJpeg());

        var asset = await uploader.UploadAsync(
            image,
            "image/jpeg",
            "journal/profile-images/reviewers");

        Assert.Equal(handler.SecureUrl, asset.SecureUrl);
        Assert.Equal(handler.Fields["public_id"], asset.PublicId);
        Assert.Equal("asset-test-123", asset.AssetId);
        Assert.Equal("jpg", asset.Format);
        Assert.Equal("image", asset.ResourceType);
        Assert.Equal(1, asset.Width);
        Assert.Equal(1, asset.Height);
        Assert.Equal(ValidJpeg().Length, asset.FileSize);
        Assert.Equal("journal/profile-images/reviewers", asset.Folder);
        Assert.Equal("https://api.cloudinary.com/v1_1/test-cloud/image/upload", handler.RequestUri?.ToString());
        Assert.Equal("test-key", handler.Fields["api_key"]);
        Assert.Equal("journal/profile-images/reviewers", handler.Fields["folder"]);
        Assert.StartsWith("profile-", handler.Fields["public_id"]);
        Assert.EndsWith(".jpg", Assert.IsType<string>(handler.FileName));
        Assert.Equal(UploadSignature(handler.Fields), handler.Fields["signature"]);
        Assert.DoesNotContain("test-secret", handler.Fields.Values);
    }

    [Fact]
    public async Task UploadRejectsUnsupportedTypeBeforeSendingRequest()
    {
        var handler = new RecordingCloudinaryHandler();
        using var httpClient = new HttpClient(handler);
        var uploader = CreateUploader(httpClient);
        using var image = new MemoryStream([0x00]);

        await Assert.ThrowsAsync<ProfileImageUploadException>(
            () => uploader.UploadAsync(image, "image/svg+xml", "journal/profile-images/reviewers"));
        Assert.Null(handler.RequestUri);
    }

    [Fact]
    public async Task UploadRejectsMismatchedSignatureAndOversizedImageBeforeSendingRequest()
    {
        var handler = new RecordingCloudinaryHandler();
        using var httpClient = new HttpClient(handler);
        using var mismatchedImage = new MemoryStream(ValidJpeg());
        var uploader = CreateUploader(httpClient);

        await Assert.ThrowsAsync<ProfileImageUploadException>(
            () => uploader.UploadAsync(
                mismatchedImage,
                "image/png",
                "journal/profile-images/reviewers"));
        Assert.Null(handler.RequestUri);

        using var oversizedImage = new MemoryStream(ValidJpeg());
        var limitedUploader = CreateUploader(httpClient, maximumBytes: 16);
        await Assert.ThrowsAsync<ProfileImageUploadException>(
            () => limitedUploader.UploadAsync(
                oversizedImage,
                "image/jpeg",
                "journal/profile-images/reviewers"));
        Assert.Null(handler.RequestUri);
    }

    [Fact]
    public async Task UploadRejectsImagesBeyondConfiguredDimensions()
    {
        var handler = new RecordingCloudinaryHandler();
        using var httpClient = new HttpClient(handler);
        using var image = new MemoryStream(ValidJpeg(width: 6001));
        var uploader = CreateUploader(httpClient);

        await Assert.ThrowsAsync<ProfileImageUploadException>(
            () => uploader.UploadAsync(
                image,
                "image/jpeg",
                "journal/profile-images/reviewers"));

        Assert.Null(handler.RequestUri);
    }

    [Fact]
    public async Task DeleteUsesSignedRequestAndDoesNotIncludeTheSecret()
    {
        var handler = new RecordingCloudinaryHandler();
        using var httpClient = new HttpClient(handler);
        var uploader = CreateUploader(httpClient);

        await uploader.DeleteAsync("journal/profile-images/reviewers/profile-existing");

        Assert.Equal("https://api.cloudinary.com/v1_1/test-cloud/image/destroy", handler.RequestUri?.ToString());
        Assert.Equal("journal/profile-images/reviewers/profile-existing", handler.Fields["public_id"]);
        Assert.Equal("test-key", handler.Fields["api_key"]);
        Assert.Equal(DeleteSignature(handler.Fields), handler.Fields["signature"]);
        Assert.DoesNotContain("test-secret", handler.Fields.Values);
    }

    private static CloudinaryProfileImageUploader CreateUploader(
        HttpClient httpClient,
        long maximumBytes = 5 * 1024 * 1024) =>
        new(
            httpClient,
            Options.Create(new CloudinaryOptions
            {
                CloudName = "test-cloud",
                ApiKey = "test-key",
                ApiSecret = "test-secret",
                MaximumImageSizeBytes = maximumBytes
            }),
            NullLogger<CloudinaryProfileImageUploader>.Instance);

    private static string UploadSignature(IReadOnlyDictionary<string, string> fields) =>
        Signature(fields, ["folder", "public_id", "timestamp"]);

    private static string DeleteSignature(IReadOnlyDictionary<string, string> fields) =>
        Signature(fields, ["public_id", "timestamp"]);

    private static string Signature(
        IReadOnlyDictionary<string, string> fields,
        string[] names)
    {
        var parameterText = string.Join(
            "&",
            fields.Where(field => names.Contains(field.Key, StringComparer.Ordinal))
                .OrderBy(field => field.Key, StringComparer.Ordinal)
                .Select(field => $"{field.Key}={field.Value}"));
        return Convert.ToHexString(
                SHA1.HashData(Encoding.UTF8.GetBytes(parameterText + "test-secret")))
            .ToLowerInvariant();
    }

    private static byte[] ValidJpeg(int width = 1, int height = 1)
    {
        var jpeg = new byte[]
        {
            0xff, 0xd8,
            0xff, 0xc0, 0x00, 0x11,
            0x08, 0x00, 0x01, 0x00, 0x01,
            0x03, 0x01, 0x11, 0x00, 0x02, 0x11, 0x00, 0x03, 0x11, 0x00,
            0xff, 0xd9
        };
        jpeg[7] = (byte)(height >> 8);
        jpeg[8] = (byte)height;
        jpeg[9] = (byte)(width >> 8);
        jpeg[10] = (byte)width;
        return jpeg;
    }

    private sealed class RecordingCloudinaryHandler : HttpMessageHandler
    {
        public Uri? RequestUri { get; private set; }
        public Dictionary<string, string> Fields { get; } = [];
        public string? FileName { get; private set; }
        public string SecureUrl { get; private set; } = "";

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri;
            if (request.RequestUri?.AbsolutePath.EndsWith("/image/destroy", StringComparison.Ordinal) == true)
            {
                var body = await request.Content!.ReadAsStringAsync(cancellationToken);
                foreach (var pair in body.Split('&', StringSplitOptions.RemoveEmptyEntries))
                {
                    var parts = pair.Split('=', 2);
                    Fields[Uri.UnescapeDataString(parts[0])] =
                        parts.Length > 1 ? Uri.UnescapeDataString(parts[1].Replace("+", " ", StringComparison.Ordinal)) : "";
                }

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"result\":\"ok\"}", Encoding.UTF8, "application/json")
                };
            }

            Assert.IsType<MultipartFormDataContent>(request.Content);
            foreach (var part in (MultipartFormDataContent)request.Content!)
            {
                var name = part.Headers.ContentDisposition?.Name?.Trim('"');
                if (name == "file")
                {
                    FileName = part.Headers.ContentDisposition?.FileName?.Trim('"');
                    continue;
                }

                if (name is not null)
                {
                    Fields[name] = await part.ReadAsStringAsync(cancellationToken);
                }
            }

            SecureUrl =
                $"https://res.cloudinary.com/test-cloud/image/upload/v1/{Fields["folder"]}/{Fields["public_id"]}.jpg";
            var response = $$"""
                {
                    "secure_url": "{{SecureUrl}}",
                    "public_id": "{{Fields["public_id"]}}",
                    "asset_id": "asset-test-123",
                    "resource_type": "image",
                    "format": "jpg",
                    "width": 1,
                    "height": 1,
                    "bytes": {{ValidJpeg().Length}},
                    "created_at": "2026-12-17T00:00:00Z",
                    "folder": "{{Fields["folder"]}}"
                }
                """;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(response, Encoding.UTF8, "application/json")
            };
        }
    }
}
