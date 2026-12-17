using System.IO.Compression;
using Journal.Web.Security;
using Microsoft.AspNetCore.Http;

namespace Journal.IntegrationTests;

public sealed class DocumentFileSignatureValidatorTests
{
    [Fact]
    public async Task ValidDocxPackageIsAccepted()
    {
        await using var stream = CreateDocxPackage();
        var file = new FormFile(stream, 0, stream.Length, "CvFile", "reviewer.docx");

        Assert.True(await DocumentFileSignatureValidator.IsSupportedDocumentAsync(file));
    }

    [Fact]
    public async Task ZipFileWithoutWordDocumentIsRejectedAsDocx()
    {
        await using var stream = new MemoryStream();
        await using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            archive.CreateEntry("[Content_Types].xml");
            archive.CreateEntry("images/picture.png");
        }

        stream.Position = 0;
        var file = new FormFile(stream, 0, stream.Length, "CvFile", "not-a-word-file.docx");

        Assert.False(await DocumentFileSignatureValidator.IsSupportedDocumentAsync(file));
    }

    private static MemoryStream CreateDocxPackage()
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            archive.CreateEntry("[Content_Types].xml");
            archive.CreateEntry("word/document.xml");
        }

        stream.Position = 0;
        return stream;
    }
}
