namespace Infrastructure.Users;

/// <summary>Reads supported image dimensions from a file header without decoding pixels.</summary>
internal static class AvatarImageDimensions
{
    private const int MaxJpegHeaderMarkers = 256;

    internal static (int Width, int Height) Read(Stream stream)
    {
        try
        {
            var header = new byte[30];
            var read = stream.Read(header, 0, header.Length);

            if (TryReadPng(header, read, out var dimensions)
                || TryReadGif(header, read, out dimensions)
                || TryReadWebP(header, read, out dimensions))
            {
                return dimensions;
            }

            if (read >= 2 && header[0] == 0xFF && header[1] == 0xD8)
            {
                return ScanJpegDimensions(stream);
            }
        }
        catch
        {
            // Malformed or non-seekable streams are reported as unknown dimensions.
        }

        return (0, 0);
    }

    private static bool TryReadPng(byte[] header, int read, out (int Width, int Height) dimensions)
    {
        dimensions = (0, 0);
        if (read < 24 || header[0] != 0x89 || header[1] != 0x50
            || header[2] != 0x4E || header[3] != 0x47)
        {
            return false;
        }

        dimensions = (ReadInt32BE(header, 16), ReadInt32BE(header, 20));
        return true;
    }

    private static bool TryReadGif(byte[] header, int read, out (int Width, int Height) dimensions)
    {
        dimensions = (0, 0);
        if (read < 10 || header[0] != 'G' || header[1] != 'I' || header[2] != 'F')
        {
            return false;
        }

        dimensions = (ReadUInt16LE(header, 6), ReadUInt16LE(header, 8));
        return true;
    }

    private static bool TryReadWebP(byte[] header, int read, out (int Width, int Height) dimensions)
    {
        dimensions = (0, 0);
        if (read < 12 || header[0] != 'R' || header[1] != 'I' || header[2] != 'F' || header[3] != 'F'
            || header[8] != 'W' || header[9] != 'E' || header[10] != 'B' || header[11] != 'P')
        {
            return false;
        }

        if (read >= 30 && IsWebPChunk(header, ' ', 0x9D, 0x01, 0x2A))
        {
            dimensions = ((ReadUInt16LE(header, 26) & 0x3FFF) + 1,
                (ReadUInt16LE(header, 28) & 0x3FFF) + 1);
            return true;
        }

        if (read >= 25 && IsWebPChunk(header, 'L') && header[20] == 0x2F)
        {
            var bits = ReadUInt32LE(header, 21);
            dimensions = ((int)(bits & 0x3FFF) + 1, (int)((bits >> 14) & 0x3FFF) + 1);
            return true;
        }

        if (read >= 30 && IsWebPChunk(header, 'X'))
        {
            var width = header[24] | (header[25] << 8) | (header[26] << 16);
            var height = header[27] | (header[28] << 8) | (header[29] << 16);
            dimensions = (width + 1, height + 1);
            return true;
        }

        return false;
    }

    private static bool IsWebPChunk(byte[] header, char chunk, int marker1 = -1, int marker2 = -1, int marker3 = -1) =>
        header[12] == 'V' && header[13] == 'P' && header[14] == '8' && header[15] == chunk
        && (marker1 < 0 || (header[23] == marker1 && header[24] == marker2 && header[25] == marker3));

    private static (int Width, int Height) ScanJpegDimensions(Stream stream)
    {
        stream.Seek(2, SeekOrigin.Begin);
        var buffer = new byte[7];

        for (var markerIndex = 0; markerIndex < MaxJpegHeaderMarkers; markerIndex++)
        {
            if (stream.Read(buffer, 0, 2) != 2 || buffer[0] != 0xFF)
            {
                break;
            }

            var marker = buffer[1];
            if (IsJpegStartOfFrame(marker))
            {
                if (stream.Read(buffer, 0, 7) < 7)
                {
                    break;
                }

                return ((buffer[5] << 8) | buffer[6], (buffer[3] << 8) | buffer[4]);
            }

            if (stream.Read(buffer, 0, 2) < 2)
            {
                break;
            }

            var segmentLength = (buffer[0] << 8) | buffer[1];
            if (segmentLength < 2 || stream.Position + segmentLength - 2 > stream.Length)
            {
                break;
            }

            stream.Seek(segmentLength - 2, SeekOrigin.Current);
        }

        return (0, 0);
    }

    private static bool IsJpegStartOfFrame(byte marker) =>
        marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC;

    private static int ReadInt32BE(byte[] bytes, int offset) =>
        (bytes[offset] << 24) | (bytes[offset + 1] << 16) | (bytes[offset + 2] << 8) | bytes[offset + 3];

    private static int ReadUInt16LE(byte[] bytes, int offset) =>
        bytes[offset] | (bytes[offset + 1] << 8);

    private static uint ReadUInt32LE(byte[] bytes, int offset) =>
        (uint)(bytes[offset] | (bytes[offset + 1] << 8) | (bytes[offset + 2] << 16) | (bytes[offset + 3] << 24));
}
