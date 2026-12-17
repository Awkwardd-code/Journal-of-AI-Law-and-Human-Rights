namespace Journal.Infrastructure.Storage;

internal static class ImageHeaderReader
{
    public static bool TryRead(
        ReadOnlySpan<byte> bytes,
        string mediaType,
        out int width,
        out int height)
    {
        width = 0;
        height = 0;
        return mediaType switch
        {
            "image/jpeg" => TryReadJpeg(bytes, out width, out height),
            "image/png" => TryReadPng(bytes, out width, out height),
            "image/webp" => TryReadWebp(bytes, out width, out height),
            _ => false
        };
    }

    private static bool TryReadPng(ReadOnlySpan<byte> bytes, out int width, out int height)
    {
        width = 0;
        height = 0;
        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];
        if (bytes.Length < 24 || !bytes[..8].SequenceEqual(signature) ||
            !bytes.Slice(12, 4).SequenceEqual("IHDR"u8))
        {
            return false;
        }

        width = ReadBigEndianInt32(bytes.Slice(16, 4));
        height = ReadBigEndianInt32(bytes.Slice(20, 4));
        return width > 0 && height > 0;
    }

    private static bool TryReadJpeg(ReadOnlySpan<byte> bytes, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (bytes.Length < 4 || bytes[0] != 0xff || bytes[1] != 0xd8)
        {
            return false;
        }

        var index = 2;
        while (index < bytes.Length)
        {
            if (bytes[index++] != 0xff)
            {
                continue;
            }

            while (index < bytes.Length && bytes[index] == 0xff)
            {
                index++;
            }

            if (index >= bytes.Length)
            {
                return false;
            }

            var marker = bytes[index++];
            if (marker is 0xd9 or 0xda)
            {
                return false;
            }

            if (marker is >= 0xd0 and <= 0xd7 or 0x01)
            {
                continue;
            }

            if (index + 2 > bytes.Length)
            {
                return false;
            }

            var segmentLength = ReadBigEndianUInt16(bytes.Slice(index, 2));
            if (segmentLength < 2 || index + segmentLength > bytes.Length)
            {
                return false;
            }

            if (IsStartOfFrame(marker))
            {
                if (segmentLength < 7)
                {
                    return false;
                }

                height = ReadBigEndianUInt16(bytes.Slice(index + 3, 2));
                width = ReadBigEndianUInt16(bytes.Slice(index + 5, 2));
                return width > 0 && height > 0;
            }

            index += segmentLength;
        }

        return false;
    }

    private static bool TryReadWebp(ReadOnlySpan<byte> bytes, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (bytes.Length < 30 ||
            !bytes[..4].SequenceEqual("RIFF"u8) ||
            !bytes.Slice(8, 4).SequenceEqual("WEBP"u8))
        {
            return false;
        }

        var index = 12;
        while (index + 8 <= bytes.Length)
        {
            var chunkType = bytes.Slice(index, 4);
            var chunkSize = ReadLittleEndianUInt32(bytes.Slice(index + 4, 4));
            var dataIndex = index + 8;
            if (chunkSize > int.MaxValue || dataIndex + (long)chunkSize > bytes.Length)
            {
                return false;
            }

            var data = bytes.Slice(dataIndex, (int)chunkSize);
            if (chunkType.SequenceEqual("VP8X"u8) && data.Length >= 10)
            {
                width = 1 + ReadLittleEndianUInt24(data.Slice(4, 3));
                height = 1 + ReadLittleEndianUInt24(data.Slice(7, 3));
                return true;
            }

            if (chunkType.SequenceEqual("VP8 "u8) &&
                data.Length >= 10 &&
                data[3] == 0x9d &&
                data[4] == 0x01 &&
                data[5] == 0x2a)
            {
                width = ReadLittleEndianUInt16(data.Slice(6, 2)) & 0x3fff;
                height = ReadLittleEndianUInt16(data.Slice(8, 2)) & 0x3fff;
                return width > 0 && height > 0;
            }

            if (chunkType.SequenceEqual("VP8L"u8) && data.Length >= 5 && data[0] == 0x2f)
            {
                width = 1 + ((data[2] & 0x3f) << 8) + data[1];
                height = 1 + ((data[4] & 0x0f) << 10) + (data[3] << 2) + ((data[2] & 0xc0) >> 6);
                return width > 0 && height > 0;
            }

            index = dataIndex + (int)chunkSize + ((int)chunkSize & 1);
        }

        return false;
    }

    private static bool IsStartOfFrame(byte marker) =>
        marker is 0xc0 or 0xc1 or 0xc2 or 0xc3 or 0xc5 or 0xc6 or 0xc7 or
            0xc9 or 0xca or 0xcb or 0xcd or 0xce or 0xcf;

    private static int ReadBigEndianInt32(ReadOnlySpan<byte> bytes) =>
        (bytes[0] << 24) | (bytes[1] << 16) | (bytes[2] << 8) | bytes[3];

    private static int ReadBigEndianUInt16(ReadOnlySpan<byte> bytes) =>
        (bytes[0] << 8) | bytes[1];

    private static int ReadLittleEndianUInt16(ReadOnlySpan<byte> bytes) =>
        bytes[0] | (bytes[1] << 8);

    private static int ReadLittleEndianUInt24(ReadOnlySpan<byte> bytes) =>
        bytes[0] | (bytes[1] << 8) | (bytes[2] << 16);

    private static uint ReadLittleEndianUInt32(ReadOnlySpan<byte> bytes) =>
        (uint)(bytes[0] | (bytes[1] << 8) | (bytes[2] << 16) | (bytes[3] << 24));
}
