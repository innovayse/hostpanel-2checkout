using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace Innovayse.Hostpanel.Plugins.TwoCheckout.Tests.Support;

/// <summary>
/// Finds and reads the files of the repository that the release and listing tests check, and reads the size of a WebP
/// image from its header, in one place.
/// </summary>
internal static class PluginFiles
{
    /// <summary>
    /// The shortest valid WebP file: the 12 byte RIFF header, a chunk header and the size fields read below.
    /// </summary>
    private const int MinWebpLength = 30;

    /// <summary>The length of every tag of the format: the container tag, the format tag and a chunk tag.</summary>
    private const int TagLength = 4;

    /// <summary>The tag every WebP file starts with, the RIFF container.</summary>
    private const string RiffTag = "RIFF";

    /// <summary>The format tag that follows the RIFF size.</summary>
    private const string WebpTag = "WEBP";

    /// <summary>The tag of the first chunk of a lossy image.</summary>
    private const string LossyChunkTag = "VP8 ";

    /// <summary>The tag of the first chunk of a lossless image.</summary>
    private const string LosslessChunkTag = "VP8L";

    /// <summary>The tag of the first chunk of an extended image.</summary>
    private const string ExtendedChunkTag = "VP8X";

    /// <summary>Where the format tag <c>WEBP</c> starts in the RIFF header.</summary>
    private const int WebpFormatOffset = 8;

    /// <summary>Where the tag of the first chunk starts.</summary>
    private const int WebpChunkOffset = 12;

    /// <summary>
    /// Where the width of a lossy (<c>VP8 </c>) image starts, as a 16 bit value with 14 significant bits.
    /// </summary>
    private const int LossyWidthOffset = 26;

    /// <summary>Where the height of a lossy (<c>VP8 </c>) image starts.</summary>
    private const int LossyHeightOffset = 28;

    /// <summary>
    /// Where the packed size of a lossless (<c>VP8L</c>) image starts: 14 bits of width minus one, then 14 bits of
    /// height minus one.
    /// </summary>
    private const int LosslessSizeOffset = 21;

    /// <summary>Where the 24 bit width minus one of an extended (<c>VP8X</c>) image starts.</summary>
    private const int ExtendedWidthOffset = 24;

    /// <summary>Where the 24 bit height minus one of an extended (<c>VP8X</c>) image starts.</summary>
    private const int ExtendedHeightOffset = 27;

    /// <summary>The number of significant bits of a lossy or lossless size field.</summary>
    private const int SizeBits = 14;

    /// <summary>The mask of the significant bits of a lossy or lossless size field.</summary>
    private const int SizeMask = (1 << SizeBits) - 1;

    /// <summary>
    /// Finds the repository root: the nearest folder above the test output that holds a solution file.
    /// </summary>
    /// <returns>The repository root folder.</returns>
    /// <exception cref="InvalidOperationException">No solution file was found above the test output.</exception>
    public static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && folder.GetFiles("*.sln").Length == 0)
        {
            folder = folder.Parent;
        }

        return folder?.FullName
            ?? throw new InvalidOperationException("The repository root was not found above the test output.");
    }

    /// <summary>Reads the text of the manifest as written in the repository.</summary>
    /// <returns>The content of <c>plugin.json</c>.</returns>
    public static string ReadManifestText()
    {
        var path = Path.Combine(RepositoryRoot(), "src", "Innovayse.Hostpanel.Plugins.TwoCheckout", "plugin.json");
        return File.ReadAllText(path);
    }

    /// <summary>Reads the manifest as written in the repository.</summary>
    /// <returns>The parsed manifest; the caller disposes it.</returns>
    public static JsonDocument ReadManifest()
    {
        return JsonDocument.Parse(ReadManifestText());
    }

    /// <summary>Reads the pixel size of a WebP image from its header.</summary>
    /// <param name="bytes">The file content.</param>
    /// <returns>
    /// The width and height, or <see langword="null"/> when the content is not a lossy, lossless or
    /// extended WebP image.
    /// </returns>
    public static (int Width, int Height)? ReadWebpSize(byte[] bytes)
    {
        if (bytes.Length < MinWebpLength
            || ReadTag(bytes, 0) != RiffTag
            || ReadTag(bytes, WebpFormatOffset) != WebpTag)
        {
            return null;
        }

        var span = bytes.AsSpan();
        return ReadTag(bytes, WebpChunkOffset) switch
        {
            LossyChunkTag => (
                BinaryPrimitives.ReadUInt16LittleEndian(span[LossyWidthOffset..]) & SizeMask,
                BinaryPrimitives.ReadUInt16LittleEndian(span[LossyHeightOffset..]) & SizeMask),
            LosslessChunkTag => ReadLosslessSize(BinaryPrimitives.ReadUInt32LittleEndian(span[LosslessSizeOffset..])),
            ExtendedChunkTag => (
                ReadUInt24(bytes, ExtendedWidthOffset) + 1,
                ReadUInt24(bytes, ExtendedHeightOffset) + 1),
            _ => null,
        };
    }

    /// <summary>Reads a four character tag.</summary>
    /// <param name="bytes">The file content.</param>
    /// <param name="offset">Where the tag starts.</param>
    /// <returns>The tag as text.</returns>
    private static string ReadTag(byte[] bytes, int offset)
    {
        return Encoding.ASCII.GetString(bytes, offset, TagLength);
    }

    /// <summary>
    /// Unpacks the size of a lossless image: 14 bits of width minus one, then 14 bits of height minus one.
    /// </summary>
    /// <param name="bits">The packed 32 bit field.</param>
    /// <returns>The width and height.</returns>
    private static (int Width, int Height) ReadLosslessSize(uint bits)
    {
        return ((int)(bits & SizeMask) + 1, (int)((bits >> SizeBits) & SizeMask) + 1);
    }

    /// <summary>Reads a 24 bit little endian value.</summary>
    /// <param name="bytes">The file content.</param>
    /// <param name="offset">Where the three bytes start.</param>
    /// <returns>The value.</returns>
    private static int ReadUInt24(byte[] bytes, int offset)
    {
        return bytes[offset] | (bytes[offset + 1] << 8) | (bytes[offset + 2] << 16);
    }
}
