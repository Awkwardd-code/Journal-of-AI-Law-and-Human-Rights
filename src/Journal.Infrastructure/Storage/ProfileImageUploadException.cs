namespace Journal.Infrastructure.Storage;

public sealed class ProfileImageUploadException : Exception
{
    public ProfileImageUploadException(string message)
        : base(message)
    {
    }

    public ProfileImageUploadException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
