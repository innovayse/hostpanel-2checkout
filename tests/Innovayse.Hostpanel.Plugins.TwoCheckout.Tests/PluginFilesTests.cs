using System.Buffers.Binary;
using System.Text;
using Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests;

/// <summary>
/// The WebP header reader that the listing tests rely on, checked on small hand built headers of each format, so a
/// wrong offset or bit layout is found here and not only on the shipped screenshots.
/// </summary>
public sealed class PluginFilesTests
{
    /// <summary>The length of a hand built header: long enough for every size field.</summary>
    private const int HeaderLength = 30;

    /// <summary>The width every case uses, in pixels.</summary>
    private const int Width = 1600;

    /// <summary>The height every case uses, in pixels.</summary>
    private const int Height = 1000;

    /// <summary>Asserts that the header reads as the size every case uses.</summary>
    /// <param name="bytes">The header.</param>
    private static void AssertSize(byte[] bytes)
    {
        var size = PluginFiles.ReadWebpSize(bytes);

        Assert.NotNull(size);
        Assert.Equal((Width, Height), size.Value);
    }

    /// <summary>
    /// Builds the start of a WebP file: the RIFF tag, a size, the format tag and the tag of the first chunk.
    /// </summary>
    /// <param name="riff">The container tag.</param>
    /// <param name="format">The format tag.</param>
    /// <param name="chunk">The tag of the first chunk.</param>
    /// <returns>The header, zero filled where nothing is written.</returns>
    private static byte[] Header(string riff, string format, string chunk)
    {
        var bytes = new byte[HeaderLength];
        Encoding.ASCII.GetBytes(riff).CopyTo(bytes, 0);
        Encoding.ASCII.GetBytes(format).CopyTo(bytes, 8);
        Encoding.ASCII.GetBytes(chunk).CopyTo(bytes, 12);
        return bytes;
    }

    /// <summary>
    /// A lossy header holds the size as two 16 bit values of which 14 bits count; the scale bits are ignored.
    /// </summary>
    [Fact]
    public void ReadWebpSize_LossyHeader_ReadsTheTwoSizeFields()
    {
        var bytes = Header("RIFF", "WEBP", "VP8 ");
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(26), Width | 0xC000);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(28), Height | 0x4000);

        AssertSize(bytes);
    }

    /// <summary>
    /// A lossless header packs width minus one and height minus one into 28 bits of one 32 bit value.
    /// </summary>
    [Fact]
    public void ReadWebpSize_LosslessHeader_ReadsThePackedSize()
    {
        var bytes = Header("RIFF", "WEBP", "VP8L");
        var packed = (uint)(Width - 1) | ((uint)(Height - 1) << 14);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(21), packed);

        AssertSize(bytes);
    }

    /// <summary>An extended header holds width minus one and height minus one as 24 bit little endian values.</summary>
    [Fact]
    public void ReadWebpSize_ExtendedHeader_ReadsTheTwo24BitFields()
    {
        var bytes = Header("RIFF", "WEBP", "VP8X");
        var width = Width - 1;
        var height = Height - 1;
        bytes[24] = (byte)(width & 0xFF);
        bytes[25] = (byte)((width >> 8) & 0xFF);
        bytes[26] = (byte)((width >> 16) & 0xFF);
        bytes[27] = (byte)(height & 0xFF);
        bytes[28] = (byte)((height >> 8) & 0xFF);
        bytes[29] = (byte)((height >> 16) & 0xFF);

        AssertSize(bytes);
    }

    /// <summary>
    /// Content that is too short, is not a RIFF file, is not a WebP file or starts with another chunk has no size.
    /// </summary>
    [Fact]
    public void ReadWebpSize_NotAWebpHeader_IsNull()
    {
        Assert.Null(PluginFiles.ReadWebpSize(new byte[HeaderLength - 1]));
        Assert.Null(PluginFiles.ReadWebpSize(Header("RIFX", "WEBP", "VP8 ")));
        Assert.Null(PluginFiles.ReadWebpSize(Header("RIFF", "WAVE", "VP8 ")));
        Assert.Null(PluginFiles.ReadWebpSize(Header("RIFF", "WEBP", "ICCP")));
    }
}
