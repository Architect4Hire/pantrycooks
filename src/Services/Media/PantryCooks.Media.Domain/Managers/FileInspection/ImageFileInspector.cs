using System.Buffers.Binary;

namespace PantryCooks.Media.Domain.Managers.FileInspection;

/// <summary>Why an inspection refused a file. Stable: a refusal's reason reaches the caller as an error code.</summary>
public static class ImageRejections
{
    /// <summary>The first bytes are not any format PantryCooks accepts.</summary>
    public const string Signature = "signature";

    /// <summary>The file ends in the middle of a structure the format requires.</summary>
    public const string Truncated = "truncated";

    /// <summary>A length, a marker or a block is not what the format allows.</summary>
    public const string Malformed = "malformed";

    /// <summary>
    /// The file holds more than one frame. PantryCooks keeps photographs, and a rendition is one picture: an
    /// animation would be published as its first frame, which is not what was uploaded. Video is ED-03's.
    /// </summary>
    public const string Animated = "animated";

    /// <summary>The picture ends before the file does. Whatever follows was not uploaded to be looked at.</summary>
    public const string TrailingBytes = "trailing_bytes";

    /// <summary>A ZIP central directory is reachable from the end of the file: a polyglot archive.</summary>
    public const string ArchiveAppended = "archive_appended";

    /// <summary>The bytes are a picture, but not the kind the request said they were.</summary>
    public const string TypeMismatch = "type_mismatch";
}

/// <summary>
/// What inspecting a file found: the format and the dimensions, or the reason it was refused.
/// </summary>
/// <param name="Format">One of <see cref="ImageFormats.Accepted"/>, when accepted.</param>
/// <param name="Width">Pixels across, from the format's own header.</param>
/// <param name="Height">Pixels down.</param>
/// <param name="Rejection">The <see cref="ImageRejections"/> reason, or null when accepted.</param>
public sealed record ImageInspection(string? Format, int Width, int Height, string? Rejection)
{
    public bool Accepted => Rejection is null;

    internal static ImageInspection Refused(string rejection) => new(null, 0, 0, rejection);

    internal static ImageInspection Of(string format, int width, int height) => new(format, width, height, null);
}

/// <summary>
/// The one reader of every picture that enters PantryCooks or is embedded in it (<c>.claude/rules/media.md</c>).
/// PNG, JPEG, WebP and GIF are walked from their signature to their last byte: every chunk length, every marker and
/// every block must land exactly where the format says, and the file must end where the picture does.
/// </summary>
/// <remarks>
/// <para>
/// Sniffing the first eight bytes says a file starts like a picture, which is what a polyglot relies on. A file that
/// decodes as a picture and also holds a ZIP archive, a shell script or a video is not an upload; it is two files
/// pretending to be one, and whichever reader downstream disagrees with ours is the one that matters. So the whole
/// file is accounted for.
/// </para>
/// <para>
/// The one allowance is a JPEG followed by complete JPEGs: a gain map, a depth map and a multi-picture file are all
/// written that way by ordinary phone cameras, and refusing them would refuse photographs. A motion photo's video
/// tail is not a JPEG and is refused, so the clip never reaches storage.
/// </para>
/// <para>
/// Independently of the walk, the last bytes are searched for a ZIP end-of-central-directory record, because that is
/// where an archive tool looks: an archive hidden inside a comment segment the walk accepted is still an archive.
/// </para>
/// <para>
/// Nothing here decodes pixels, so a malformed file costs no memory and no time beyond its own length. Dimension and
/// pixel-count limits are the business layer's, over the dimensions this reports.
/// </para>
/// </remarks>
public static class ImageFileInspector
{
    /// <summary>The window an archive tool reads an end-of-central-directory record from: its comment may be 64 KiB.</summary>
    private const int ZipTrailerWindow = (64 * 1024) + 22;

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>
    /// Inspects <paramref name="bytes"/> completely.
    /// </summary>
    /// <param name="bytes">The whole file, as <c>BoundedCopy</c> read it.</param>
    /// <param name="declaredMediaType">
    /// What the request said it was. When it names an accepted format and the bytes are another, the file is refused:
    /// the two disagreeing is itself the problem, whichever is right.
    /// </param>
    public static ImageInspection Inspect(ReadOnlySpan<byte> bytes, string? declaredMediaType = null)
    {
        var inspection = Walk(bytes);
        if (!inspection.Accepted)
        {
            return inspection;
        }

        if (HasZipTrailer(bytes))
        {
            return ImageInspection.Refused(ImageRejections.ArchiveAppended);
        }

        var declared = ImageFormats.FormatOf(declaredMediaType);
        return declared is not null && declared != inspection.Format
            ? ImageInspection.Refused(ImageRejections.TypeMismatch)
            : inspection;
    }

    private static ImageInspection Walk(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= PngSignature.Length && bytes[..PngSignature.Length].SequenceEqual(PngSignature))
        {
            return Png(bytes);
        }

        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
        {
            return Jpeg(bytes);
        }

        if (bytes.Length >= 12 && bytes[..4].SequenceEqual("RIFF"u8) && bytes[8..12].SequenceEqual("WEBP"u8))
        {
            return WebP(bytes);
        }

        if (bytes.Length >= 6 && (bytes[..6].SequenceEqual("GIF87a"u8) || bytes[..6].SequenceEqual("GIF89a"u8)))
        {
            return Gif(bytes);
        }

        return ImageInspection.Refused(ImageRejections.Signature);
    }

    /// <summary>
    /// PNG is a signature and a chain of length-tagged chunks. IHDR must come first and carry the dimensions, IEND
    /// must come last, and the file must end with it.
    /// </summary>
    private static ImageInspection Png(ReadOnlySpan<byte> bytes)
    {
        var at = PngSignature.Length;
        var width = 0;
        var height = 0;
        var first = true;

        while (true)
        {
            // Length, type, data, CRC.
            if (at + 8 > bytes.Length)
            {
                return ImageInspection.Refused(ImageRejections.Truncated);
            }

            var length = BinaryPrimitives.ReadUInt32BigEndian(bytes[at..]);

            // In long, not int: a declared length near int.MaxValue wraps negative in int arithmetic, passes a
            // bounds check and then throws while slicing — a 500 instead of a refusal.
            var type = bytes.Slice(at + 4, 4);
            var dataAt = (long)at + 8;
            if (dataAt + length + 4 > bytes.Length)
            {
                return ImageInspection.Refused(ImageRejections.Truncated);
            }

            if (first)
            {
                if (!type.SequenceEqual("IHDR"u8) || length != 13)
                {
                    return ImageInspection.Refused(ImageRejections.Malformed);
                }

                width = (int)BinaryPrimitives.ReadUInt32BigEndian(bytes[(int)dataAt..]);
                height = (int)BinaryPrimitives.ReadUInt32BigEndian(bytes[((int)dataAt + 4)..]);
                if (width <= 0 || height <= 0)
                {
                    return ImageInspection.Refused(ImageRejections.Malformed);
                }

                first = false;
            }

            at = (int)(dataAt + length + 4);

            if (type.SequenceEqual("IEND"u8))
            {
                return at == bytes.Length
                    ? ImageInspection.Of(ImageFormats.Png, width, height)
                    : ImageInspection.Refused(ImageRejections.TrailingBytes);
            }
        }
    }

    /// <summary>
    /// JPEG is a chain of markers; the scan after SOS is entropy-coded bytes in which a 0xFF is followed by 0x00 or
    /// by a restart marker. The file ends at EOI — or at the EOI of the last of several complete JPEGs.
    /// </summary>
    private static ImageInspection Jpeg(ReadOnlySpan<byte> bytes)
    {
        var at = 0;
        var width = 0;
        var height = 0;
        var pictures = 0;

        while (at < bytes.Length)
        {
            if (at + 2 > bytes.Length)
            {
                return ImageInspection.Refused(ImageRejections.Truncated);
            }

            if (bytes[at] != 0xFF)
            {
                return ImageInspection.Refused(ImageRejections.Malformed);
            }

            // Any number of 0xFF fill bytes may precede a marker.
            var markerAt = at + 1;
            while (markerAt < bytes.Length && bytes[markerAt] == 0xFF)
            {
                markerAt++;
            }

            if (markerAt >= bytes.Length)
            {
                return ImageInspection.Refused(ImageRejections.Truncated);
            }

            var marker = bytes[markerAt];
            at = markerAt + 1;

            switch (marker)
            {
                // SOI: the first picture, or the next one of a multi-picture file.
                case 0xD8:
                    pictures++;
                    continue;

                // EOI: this picture is complete. Only another complete JPEG may follow.
                case 0xD9:
                    if (at == bytes.Length)
                    {
                        return width > 0 && height > 0
                            ? ImageInspection.Of(ImageFormats.Jpeg, width, height)
                            : ImageInspection.Refused(ImageRejections.Malformed);
                    }

                    // Encoders pad the last EOI to a block boundary with 0x00 or 0xFF, which carry nothing.
                    var afterPadding = at;
                    while (afterPadding < bytes.Length && bytes[afterPadding] is 0x00 or 0xFF)
                    {
                        afterPadding++;
                    }

                    if (afterPadding == bytes.Length)
                    {
                        return width > 0 && height > 0
                            ? ImageInspection.Of(ImageFormats.Jpeg, width, height)
                            : ImageInspection.Refused(ImageRejections.Malformed);
                    }

                    if (at + 3 > bytes.Length || bytes[at] != 0xFF || bytes[at + 1] != 0xD8 || bytes[at + 2] != 0xFF)
                    {
                        // A video tail, an archive, a script: whatever it is, it was not uploaded to be looked at.
                        return ImageInspection.Refused(ImageRejections.TrailingBytes);
                    }

                    continue;

                // Standalone markers with no segment: TEM and the eight restart markers.
                case 0x01:
                case >= 0xD0 and <= 0xD7:
                    continue;

                default:
                    break;
            }

            if (at + 2 > bytes.Length)
            {
                return ImageInspection.Refused(ImageRejections.Truncated);
            }

            // A segment's length counts its own two bytes.
            var length = BinaryPrimitives.ReadUInt16BigEndian(bytes[at..]);
            if (length < 2 || at + length > bytes.Length)
            {
                return ImageInspection.Refused(length < 2 ? ImageRejections.Malformed : ImageRejections.Truncated);
            }

            // A frame header: the dimensions of the first picture are the asset's.
            var isFrameHeader = marker is (>= 0xC0 and <= 0xC3) or (>= 0xC5 and <= 0xC7) or (>= 0xC9 and <= 0xCB) or (>= 0xCD and <= 0xCF);
            if (isFrameHeader && pictures == 1)
            {
                if (length < 8)
                {
                    return ImageInspection.Refused(ImageRejections.Malformed);
                }

                height = BinaryPrimitives.ReadUInt16BigEndian(bytes[(at + 3)..]);
                width = BinaryPrimitives.ReadUInt16BigEndian(bytes[(at + 5)..]);
                if (width <= 0 || height <= 0)
                {
                    return ImageInspection.Refused(ImageRejections.Malformed);
                }
            }

            at += length;

            if (marker == 0xDA)
            {
                // The entropy-coded scan: step over it to the next real marker.
                at = EndOfScan(bytes, at);
                if (at < 0)
                {
                    return ImageInspection.Refused(ImageRejections.Truncated);
                }
            }
        }

        return ImageInspection.Refused(ImageRejections.Truncated);
    }

    /// <summary>
    /// The index of the 0xFF that begins the next marker after a scan, or -1 when the file ends inside it. Inside a
    /// scan a 0xFF means a stuffed byte (0xFF 0x00), a restart marker, or a fill byte before the next marker.
    /// </summary>
    private static int EndOfScan(ReadOnlySpan<byte> bytes, int from)
    {
        for (var at = from; at < bytes.Length; at++)
        {
            if (bytes[at] != 0xFF)
            {
                continue;
            }

            var next = at + 1;
            while (next < bytes.Length && bytes[next] == 0xFF)
            {
                next++;
            }

            if (next >= bytes.Length)
            {
                return -1;
            }

            // Stuffing and restart markers belong to the scan; anything else ends it.
            if (bytes[next] != 0x00 && bytes[next] is < 0xD0 or > 0xD7)
            {
                return at;
            }

            at = next;
        }

        return -1;
    }

    /// <summary>
    /// WebP is a RIFF file: a declared size that must be the file's, and chunks that must tile its payload exactly.
    /// The dimensions come from VP8X's canvas, or from the one frame chunk.
    /// </summary>
    private static ImageInspection WebP(ReadOnlySpan<byte> bytes)
    {
        var declared = BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]);
        if (declared > int.MaxValue - 8)
        {
            return ImageInspection.Refused(ImageRejections.Malformed);
        }

        var end = 8 + (int)declared;
        if (end > bytes.Length)
        {
            return ImageInspection.Refused(ImageRejections.Truncated);
        }

        // A RIFF file is padded to an even length, and some encoders count the pad byte out of the declared size.
        if (end != bytes.Length && !(end + 1 == bytes.Length && (declared & 1) == 1 && bytes[end] == 0x00))
        {
            return ImageInspection.Refused(ImageRejections.TrailingBytes);
        }

        var at = 12;
        var width = 0;
        var height = 0;

        while (at < end)
        {
            if (at + 8 > end)
            {
                return ImageInspection.Refused(ImageRejections.Truncated);
            }

            var fourcc = bytes.Slice(at, 4);
            var size = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(at + 4)..]);
            if (size > int.MaxValue - 9)
            {
                return ImageInspection.Refused(ImageRejections.Malformed);
            }

            var payloadAt = at + 8;
            if (payloadAt + (int)size > end)
            {
                return ImageInspection.Refused(ImageRejections.Truncated);
            }

            var payload = bytes.Slice(payloadAt, (int)size);

            // An animated WebP carries ANIM and one ANMF per frame. One picture, as above.
            if (fourcc.SequenceEqual("ANIM"u8) || fourcc.SequenceEqual("ANMF"u8))
            {
                return ImageInspection.Refused(ImageRejections.Animated);
            }

            if (width == 0)
            {
                if (fourcc.SequenceEqual("VP8X"u8) && size >= 10)
                {
                    width = ThreeByteLittleEndian(payload[4..]) + 1;
                    height = ThreeByteLittleEndian(payload[7..]) + 1;
                }
                else if (fourcc.SequenceEqual("VP8 "u8) && size >= 10
                    && payload[3] == 0x9D && payload[4] == 0x01 && payload[5] == 0x2A)
                {
                    width = BinaryPrimitives.ReadUInt16LittleEndian(payload[6..]) & 0x3FFF;
                    height = BinaryPrimitives.ReadUInt16LittleEndian(payload[8..]) & 0x3FFF;
                }
                else if (fourcc.SequenceEqual("VP8L"u8) && size >= 5 && payload[0] == 0x2F)
                {
                    // Fourteen bits each, less one, packed little-endian after the signature byte.
                    var packed = BinaryPrimitives.ReadUInt32LittleEndian(payload[1..]);
                    width = (int)(packed & 0x3FFF) + 1;
                    height = (int)((packed >> 14) & 0x3FFF) + 1;
                }
            }

            // Chunks are padded to an even length; the pad byte is not part of the payload.
            at = payloadAt + (int)size + ((size & 1) == 1 ? 1 : 0);
        }

        return at == end && width > 0 && height > 0
            ? ImageInspection.Of(ImageFormats.WebP, width, height)
            : ImageInspection.Refused(ImageRejections.Malformed);
    }

    /// <summary>
    /// GIF is a header, an optional colour table, then blocks until the trailer. Every data sub-block's length is
    /// followed by exactly that many bytes, so the whole file is accounted for.
    /// </summary>
    private static ImageInspection Gif(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 13)
        {
            return ImageInspection.Refused(ImageRejections.Truncated);
        }

        var width = BinaryPrimitives.ReadUInt16LittleEndian(bytes[6..]);
        var height = BinaryPrimitives.ReadUInt16LittleEndian(bytes[8..]);
        if (width == 0 || height == 0)
        {
            return ImageInspection.Refused(ImageRejections.Malformed);
        }

        var at = 13;
        if ((bytes[10] & 0x80) != 0)
        {
            at += ColourTableBytes(bytes[10]);
        }

        var frames = 0;

        while (true)
        {
            if (at >= bytes.Length)
            {
                return ImageInspection.Refused(ImageRejections.Truncated);
            }

            var block = bytes[at++];
            switch (block)
            {
                // Trailer: the file ends here or it is not a GIF alone.
                case 0x3B:
                    return at == bytes.Length
                        ? ImageInspection.Of(ImageFormats.Gif, width, height)
                        : ImageInspection.Refused(ImageRejections.TrailingBytes);

                // An extension: its label, then its data sub-blocks.
                case 0x21:
                    if (at >= bytes.Length)
                    {
                        return ImageInspection.Refused(ImageRejections.Truncated);
                    }

                    at++;
                    at = EndOfSubBlocks(bytes, at);
                    break;

                // An image: its descriptor, its optional local colour table, its code size, then its sub-blocks.
                case 0x2C:
                    if (++frames > 1)
                    {
                        return ImageInspection.Refused(ImageRejections.Animated);
                    }

                    if (at + 9 > bytes.Length)
                    {
                        return ImageInspection.Refused(ImageRejections.Truncated);
                    }

                    var packed = bytes[at + 8];
                    at += 9;
                    if ((packed & 0x80) != 0)
                    {
                        at += ColourTableBytes(packed);
                    }

                    if (at >= bytes.Length)
                    {
                        return ImageInspection.Refused(ImageRejections.Truncated);
                    }

                    at++;
                    at = EndOfSubBlocks(bytes, at);
                    break;

                default:
                    return ImageInspection.Refused(ImageRejections.Malformed);
            }

            if (at < 0)
            {
                return ImageInspection.Refused(ImageRejections.Truncated);
            }
        }
    }

    /// <summary>Three bytes of colour per entry, 2^(n+1) entries.</summary>
    private static int ColourTableBytes(byte packed) => 3 * (1 << ((packed & 0x07) + 1));

    /// <summary>
    /// The index just past a chain of data sub-blocks (each a length byte and that many bytes, ended by a zero
    /// length), or -1 when the file ends inside it.
    /// </summary>
    private static int EndOfSubBlocks(ReadOnlySpan<byte> bytes, int from)
    {
        var at = from;
        while (true)
        {
            if (at >= bytes.Length)
            {
                return -1;
            }

            var length = bytes[at++];
            if (length == 0)
            {
                return at;
            }

            at += length;
            if (at > bytes.Length)
            {
                return -1;
            }
        }
    }

    private static int ThreeByteLittleEndian(ReadOnlySpan<byte> bytes) =>
        bytes[0] | (bytes[1] << 8) | (bytes[2] << 16);

    /// <summary>
    /// Whether a ZIP end-of-central-directory record is reachable from the end of the file — a Zip64 one included.
    /// An archive tool finds the archive by looking backwards from the last byte, so this looks where it looks, and
    /// not at the signature a zip's first member would have.
    /// </summary>
    private static bool HasZipTrailer(ReadOnlySpan<byte> bytes)
    {
        var from = Math.Max(0, bytes.Length - ZipTrailerWindow);
        var window = bytes[from..];

        for (var at = 0; at + 4 <= window.Length; at++)
        {
            if (window[at] != 0x50 || window[at + 1] != 0x4B)
            {
                continue;
            }

            // PK\x05\x06 ends a ZIP; PK\x06\x06 ends a Zip64 one.
            if ((window[at + 2] == 0x05 && window[at + 3] == 0x06) || (window[at + 2] == 0x06 && window[at + 3] == 0x06))
            {
                return true;
            }
        }

        return false;
    }
}
