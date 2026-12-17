using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Journal.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Journal.Infrastructure.Storage;

public sealed class CloudinaryProfileImageUploader : IProfileImageUploader
{
    private static readonly HashSet<string> SupportedMediaTypes =
        ["image/jpeg", "image/png", "image/webp"];

    private readonly HttpClient _httpClient;
    private readonly CloudinaryOptions _options;
    private readonly ILogger<CloudinaryProfileImageUploader> _logger;

    public CloudinaryProfileImageUploader(
        HttpClient httpClient,
        IOptions<CloudinaryOptions> options,
        ILogger<CloudinaryProfileImageUploader> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<ImageAsset> UploadAsync(
        Stream image,
        string mediaType,
        string folder,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (!SupportedMediaTypes.Contains(mediaType))
        {
            throw new ProfileImageUploadException("Choose a JPEG, PNG, or WebP image.");
        }

        var imageBytes = await ReadAndValidateImageAsync(image, mediaType, cancellationToken);
        var cloudName = GetCloudName();
        var apiKey = _options.ApiKey.Trim();
        var apiSecret = GetApiSecret();
        var normalizedFolder = ValidateFolder(folder);
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            .ToString(CultureInfo.InvariantCulture);
        var publicId = $"profile-{Guid.NewGuid():N}";
        var parameters = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["folder"] = normalizedFolder,
            ["public_id"] = publicId,
            ["timestamp"] = timestamp
        };
        var signature = CreateSignature(parameters, apiSecret);
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(apiKey), "api_key");
        form.Add(new StringContent(timestamp), "timestamp");
        form.Add(new StringContent(normalizedFolder), "folder");
        form.Add(new StringContent(publicId), "public_id");
        form.Add(new StringContent(signature), "signature");
        var fileContent = new StreamContent(new MemoryStream(imageBytes, writable: false));
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        form.Add(fileContent, "file", $"{publicId}{GetExtension(mediaType)}");

        var endpoint = new Uri(
            $"https://api.cloudinary.com/v1_1/{Uri.EscapeDataString(cloudName)}/image/upload");
        try
        {
            using var response = await _httpClient.PostAsync(endpoint, form, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Cloudinary image upload returned HTTP {StatusCode}.",
                    (int)response.StatusCode);
                throw new ProfileImageUploadException(
                    "Cloudinary could not accept the image. Check the image and try again.");
            }

            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            using var document = JsonDocument.Parse(responseBody);
            return ParseImageAsset(document.RootElement, cloudName, normalizedFolder);
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning(
                "Cloudinary image upload request failed ({ExceptionType}).",
                exception.GetType().Name);
            throw new ProfileImageUploadException(
                "Cloudinary could not be reached. Check your connection and try again.",
                exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Cloudinary image upload timed out.");
            throw new ProfileImageUploadException(
                "The Cloudinary upload timed out. Try again.",
                exception);
        }
        catch (JsonException exception)
        {
            _logger.LogWarning(
                "Cloudinary image response could not be parsed ({ExceptionType}).",
                exception.GetType().Name);
            throw new ProfileImageUploadException(
                "Cloudinary returned an unreadable image response. Try again.",
                exception);
        }
    }

    public async Task DeleteAsync(
        string publicId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(publicId) ||
            publicId.Length > 255 ||
            publicId.Contains("..", StringComparison.Ordinal) ||
            publicId.Any(character => !(char.IsAsciiLetterOrDigit(character) ||
                character is '-' or '_' or '/' or '.')))
        {
            throw new ArgumentException("The Cloudinary public ID is invalid.", nameof(publicId));
        }

        var cloudName = GetCloudName();
        var apiKey = _options.ApiKey.Trim();
        var apiSecret = GetApiSecret();
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
            .ToString(CultureInfo.InvariantCulture);
        var parameters = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["public_id"] = publicId,
            ["timestamp"] = timestamp
        };
        var signature = CreateSignature(parameters, apiSecret);
        using var form = new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("api_key", apiKey),
            new KeyValuePair<string, string>("public_id", publicId),
            new KeyValuePair<string, string>("timestamp", timestamp),
            new KeyValuePair<string, string>("signature", signature)
        ]);
        var endpoint = new Uri(
            $"https://api.cloudinary.com/v1_1/{Uri.EscapeDataString(cloudName)}/image/destroy");

        try
        {
            using var response = await _httpClient.PostAsync(endpoint, form, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Cloudinary image deletion returned HTTP {StatusCode}.",
                    (int)response.StatusCode);
                throw new ProfileImageUploadException(
                    "Cloudinary could not delete the previous image. Cleanup will be retried.");
            }

            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
            using var document = JsonDocument.Parse(responseBody);
            var result = document.RootElement.TryGetProperty("result", out var resultElement)
                ? resultElement.GetString()
                : null;
            if (result is not ("ok" or "not found"))
            {
                _logger.LogWarning("Cloudinary returned an unexpected image deletion result.");
                throw new ProfileImageUploadException(
                    "Cloudinary could not confirm image deletion. Cleanup will be retried.");
            }
        }
        catch (HttpRequestException exception)
        {
            _logger.LogWarning(
                "Cloudinary image deletion request failed ({ExceptionType}).",
                exception.GetType().Name);
            throw new ProfileImageUploadException(
                "Cloudinary could not be reached to delete the previous image.",
                exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("Cloudinary image deletion timed out.");
            throw new ProfileImageUploadException(
                "Cloudinary image deletion timed out.",
                exception);
        }
        catch (JsonException exception)
        {
            _logger.LogWarning(
                "Cloudinary image deletion response could not be parsed ({ExceptionType}).",
                exception.GetType().Name);
            throw new ProfileImageUploadException(
                "Cloudinary returned an unreadable image deletion response.",
                exception);
        }
    }

    private async Task<byte[]> ReadAndValidateImageAsync(
        Stream image,
        string mediaType,
        CancellationToken cancellationToken)
    {
        var maximumBytes = _options.MaximumImageSizeBytes;
        if (maximumBytes is <= 0 or > 10 * 1024 * 1024)
        {
            throw new InvalidOperationException(
                "Cloudinary:MaximumImageSizeBytes must be between 1 byte and 10 MB.");
        }

        using var buffer = new MemoryStream((int)Math.Min(maximumBytes, 1024 * 1024));
        var chunk = new byte[64 * 1024];
        while (true)
        {
            var read = await image.ReadAsync(chunk.AsMemory(), cancellationToken);
            if (read == 0)
            {
                break;
            }

            if (buffer.Length + read > maximumBytes)
            {
                throw new ProfileImageUploadException(
                    $"Choose an image up to {maximumBytes / (1024 * 1024)} MB.");
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }

        if (!ImageHeaderReader.TryRead(buffer.GetBuffer().AsSpan(0, (int)buffer.Length), mediaType,
                out var width, out var height))
        {
            throw new ProfileImageUploadException(
                "The selected file is not a valid JPEG, PNG, or WebP image.");
        }

        if (_options.MaximumImageWidth <= 0 ||
            _options.MaximumImageHeight <= 0 ||
            _options.MaximumImagePixels <= 0)
        {
            throw new InvalidOperationException("Cloudinary image dimension settings must be positive.");
        }

        if (width > _options.MaximumImageWidth ||
            height > _options.MaximumImageHeight ||
            (long)width * height > _options.MaximumImagePixels)
        {
            throw new ProfileImageUploadException(
                $"Choose an image no larger than {_options.MaximumImageWidth} × {_options.MaximumImageHeight} pixels.");
        }

        return buffer.ToArray();
    }

    private ImageAsset ParseImageAsset(
        JsonElement element,
        string cloudName,
        string fallbackFolder)
    {
        var secureUrl = GetString(element, "secure_url");
        var publicId = GetString(element, "public_id");
        var resourceType = GetString(element, "resource_type");
        var format = GetString(element, "format");
        var width = GetInt32(element, "width");
        var height = GetInt32(element, "height");
        var fileSize = GetInt64(element, "bytes");
        var createdAtText = GetString(element, "created_at");
        if (!IsCloudinarySecureUrl(secureUrl, cloudName) ||
            string.IsNullOrWhiteSpace(publicId) ||
            resourceType != "image" ||
            string.IsNullOrWhiteSpace(format) ||
            width <= 0 ||
            height <= 0 ||
            fileSize <= 0 ||
            !DateTimeOffset.TryParse(
                createdAtText,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal,
                out var createdAt))
        {
            _logger.LogWarning("Cloudinary returned incomplete or invalid image metadata.");
            throw new ProfileImageUploadException(
                "Cloudinary returned invalid image metadata. Try again.");
        }

        var folder = element.TryGetProperty("folder", out var folderElement) &&
                     folderElement.ValueKind == JsonValueKind.String
            ? folderElement.GetString()
            : fallbackFolder;
        return new ImageAsset
        {
            PublicId = publicId,
            AssetId = TryGetString(element, "asset_id"),
            SecureUrl = secureUrl!,
            Format = format,
            ResourceType = resourceType,
            Width = width,
            Height = height,
            FileSize = fileSize,
            Folder = string.IsNullOrWhiteSpace(folder) ? fallbackFolder : folder,
            CreatedAtUtc = createdAt.UtcDateTime,
            UpdatedAtUtc = DateTime.UtcNow
        };
    }

    private string GetCloudName()
    {
        var cloudName = _options.CloudName.Trim();
        if (string.IsNullOrWhiteSpace(cloudName) ||
            !cloudName.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_'))
        {
            throw new ProfileImageUploadException(
                "Cloudinary uploads are not configured with a valid cloud name.");
        }

        return cloudName;
    }

    private string GetApiSecret()
    {
        var apiKey = _options.ApiKey.Trim();
        var apiSecret = _options.ApiSecret.Trim();
        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(apiSecret))
        {
            throw new ProfileImageUploadException(
                "Cloudinary uploads are not configured. Set Cloudinary__ApiKey and Cloudinary__ApiSecret.");
        }

        return apiSecret;
    }

    private string ValidateFolder(string folder)
    {
        var configuredRoot = _options.ProfileImageFolder.Trim().Trim('/');
        var candidate = folder.Trim().Trim('/');
        var validSegments = candidate.Split('/').All(segment =>
            segment.Length > 0 &&
            segment != "." &&
            segment != ".." &&
            segment.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_'));
        if (string.IsNullOrWhiteSpace(configuredRoot) ||
            !candidate.StartsWith(configuredRoot, StringComparison.Ordinal) ||
            (candidate.Length > configuredRoot.Length && candidate[configuredRoot.Length] != '/') ||
            !validSegments)
        {
            throw new ArgumentException("The Cloudinary image folder is invalid.", nameof(folder));
        }

        return candidate;
    }

    private static string CreateSignature(
        IReadOnlyDictionary<string, string> parameters,
        string apiSecret)
    {
        var parameterText = string.Join(
            "&",
            parameters.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => $"{pair.Key}={pair.Value}"));
        var input = Encoding.UTF8.GetBytes(parameterText + apiSecret);
        return Convert.ToHexString(SHA1.HashData(input)).ToLowerInvariant();
    }

    private static bool IsCloudinarySecureUrl(string? value, string cloudName) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps &&
        string.Equals(uri.Host, "res.cloudinary.com", StringComparison.OrdinalIgnoreCase) &&
        uri.AbsolutePath.StartsWith(
            $"/{cloudName}/image/upload/",
            StringComparison.Ordinal);

    private static string GetString(JsonElement element, string propertyName) =>
        TryGetString(element, propertyName) ?? "";

    private static string? TryGetString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static int GetInt32(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) && value.TryGetInt32(out var result)
            ? result
            : 0;

    private static long GetInt64(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) && value.TryGetInt64(out var result)
            ? result
            : 0;

    private static string GetExtension(string mediaType) => mediaType switch
    {
        "image/jpeg" => ".jpg",
        "image/png" => ".png",
        _ => ".webp"
    };
}
