namespace Journal.Infrastructure.Storage;

public sealed class PrivateFileStorageOptions
{
    public const string SectionName = "FileStorage";
    public string PrivateRoot { get; set; } = "App_Data/private";
}
