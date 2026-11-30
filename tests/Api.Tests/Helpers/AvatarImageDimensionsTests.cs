using Infrastructure.Users;
using System.Buffers.Binary;
using System.Text;

namespace Api.Tests.Helpers;

public class AvatarImageDimensionsTests
{
    [Fact]
    public void Read_PngHeader_ReturnsBigEndianDimensions()
    {
        var header = new byte[24];
        header[0] = 0x89;
        Encoding.ASCII.GetBytes("PNG").CopyTo(header, 1);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(16, 4), 40);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(20, 4), 30);

        Assert.Equal((40, 30), Read(header));
    }

    [Fact]
    public void Read_GifHeader_ReturnsLittleEndianDimensions()
    {
        var header = Encoding.ASCII.GetBytes("GIF89a").Concat(new byte[6]).ToArray();
        header[6] = 40;
        header[8] = 30;

        Assert.Equal((40, 30), Read(header));
    }

    [Fact]
    public void Read_WebpLossyHeader_ReturnsDimensions()
    {
        var header = WebpHeader("VP8 ");
        header[23] = 0x9D;
        header[24] = 0x01;
        header[25] = 0x2A;
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(26, 2), 31);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(28, 2), 29);

        Assert.Equal((32, 30), Read(header));
    }

    [Fact]
    public void Read_WebpLosslessHeader_ReturnsPackedDimensions()
    {
        var header = WebpHeader("VP8L");
        header[20] = 0x2F;
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(21, 4), (29u << 14) | 31u);

        Assert.Equal((32, 30), Read(header));
    }

    [Fact]
    public void Read_WebpExtendedHeader_ReturnsCanvasDimensions()
    {
        var header = WebpHeader("VP8X");
        header[24] = 31;
        header[27] = 29;

        Assert.Equal((32, 30), Read(header));
    }

    [Fact]
    public void Read_JpegSkipsMetadataAndReadsFrameDimensions()
    {
        var header = new byte[]
        {
            0xFF, 0xD8,
            0xFF, 0xE0, 0x00, 0x04, 0xAA, 0xBB,
            0xFF, 0xC0, 0x00, 0x07, 0x08, 0x00, 0x20, 0x00, 0x30,
        };

        Assert.Equal((48, 32), Read(header));
    }

    [Fact]
    public void Read_JpegWithExcessiveMetadataMarkersStopsAtTheHeaderLimit()
    {
        var header = new byte[2 + 4 * 300];
        header[0] = 0xFF;
        header[1] = 0xD8;
        for (var marker = 0; marker < 300; marker++)
        {
            var offset = 2 + marker * 4;
            header[offset] = 0xFF;
            header[offset + 1] = 0xE0;
            header[offset + 3] = 0x02;
        }

        Assert.Equal((0, 0), Read(header));
    }

    [Fact]
    public void Read_JpegWithSegmentExtendingPastEndStopsSafely()
    {
        var header = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0xFF, 0xFF, 0xAA };

        Assert.Equal((0, 0), Read(header));
    }

    [Fact]
    public void Read_InvalidOrTooShortHeader_ReturnsUnknownDimensions()
    {
        Assert.Equal((0, 0), Read([0x01, 0x02, 0x03]));
        Assert.Equal((0, 0), Read(new byte[30]));
        Assert.Equal((0, 0), AvatarImageDimensions.Read(new NonSeekableStream(
            [0xFF, 0xD8, 0xFF, 0xC0, 0, 7, 8, 0, 32, 0, 32, 0])));
    }

    private static (int Width, int Height) Read(byte[] header) =>
        AvatarImageDimensions.Read(new MemoryStream(header));

    private static byte[] WebpHeader(string chunk)
    {
        var header = new byte[30];
        Encoding.ASCII.GetBytes("RIFF").CopyTo(header, 0);
        Encoding.ASCII.GetBytes("WEBP").CopyTo(header, 8);
        Encoding.ASCII.GetBytes(chunk).CopyTo(header, 12);
        return header;
    }

    private sealed class NonSeekableStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;

        public override long Seek(long offset, SeekOrigin loc) =>
            throw new NotSupportedException("Seeking is unavailable.");
    }
}
