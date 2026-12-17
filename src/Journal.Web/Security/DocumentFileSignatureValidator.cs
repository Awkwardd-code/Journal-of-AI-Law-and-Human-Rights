using System.IO.Compression;
using Microsoft.AspNetCore.Http;

namespace Journal.Web.Security;

public static class DocumentFileSignatureValidator
{
    public static async Task<bool> IsSupportedDocumentAsync(
        IFormFile file,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        var extension = Path.GetExtension(Path.GetFileName(file.FileName)).ToLowerInvariant();
        if (extension is not (".pdf" or ".doc" or ".docx"))
        {
            return false;
        }

        await using var stream = file.OpenReadStream();
        var header = new byte[8];
        var bytesRead = 0;
        while (bytesRead < header.Length)
        {
            var read = await stream.ReadAsync(header.AsMemory(bytesRead), cancellationToken);
            if (read == 0)
            {
                break;
            }

            bytesRead += read;
        }
        if (extension == ".pdf")
        {
            return bytesRead >= 5 && header.AsSpan(0, 5).SequenceEqual("%PDF-"u8);
        }

        if (extension == ".doc")
        {
            return bytesRead >= 8 &&
                   header.AsSpan().SequenceEqual(
                       new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 });
        }

        if (bytesRead < 4 ||
            header[0] != 0x50 ||
            header[1] != 0x4B ||
            header[2] != 0x03 ||
            header[3] != 0x04 ||
            !stream.CanSeek)
        {
            return false;
        }

        try
        {
            stream.Position = 0;
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            return archive.GetEntry("[Content_Types].xml") is not null &&
                   archive.GetEntry("word/document.xml") is not null &&
                   archive.GetEntry("word/vbaProject.bin") is null;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }
}
