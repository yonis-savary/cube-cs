using System.Text;
using Microsoft.AspNetCore.StaticFiles;

namespace Cube.Web.Http;

public static class MimeTypes
{
    public const string Default = "application/octet-stream";

    // ASP.NET Core knows no .flac, and gives .ogg the video type where RFC 5334 reserves .ogg for Ogg audio
    static readonly FileExtensionContentTypeProvider Extensions = new()
    {
        Mappings =
        {
            [".flac"] = "audio/flac",
            [".ogg"] = "audio/ogg",
        },
    };

    static readonly (byte[] Signature, int Offset, string Type)[] Signatures =
    [
        ([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], 0, "image/png"),
        ([0xFF, 0xD8, 0xFF], 0, "image/jpeg"),
        ("GIF87a"u8.ToArray(), 0, "image/gif"),
        ("GIF89a"u8.ToArray(), 0, "image/gif"),
        ("WEBP"u8.ToArray(), 8, "image/webp"),
        ("%PDF-"u8.ToArray(), 0, "application/pdf"),
        ([0x50, 0x4B, 0x03, 0x04], 0, "application/zip"),
        ([0x1F, 0x8B], 0, "application/gzip"),
        ("ID3"u8.ToArray(), 0, "audio/mpeg"),
        ("OggS"u8.ToArray(), 0, "audio/ogg"),
        ("fLaC"u8.ToArray(), 0, "audio/flac"),
        ("ftyp"u8.ToArray(), 4, "video/mp4"),
    ];

    public static string FromFileName(string fileName) =>
        Extensions.TryGetContentType(fileName, out var type) ? type : Default;

    public static string FromContent(ReadOnlySpan<byte> content)
    {
        foreach (var (signature, offset, type) in Signatures)
        {
            if (content.Length >= offset + signature.Length && content.Slice(offset, signature.Length).SequenceEqual(signature))
                return type;
        }

        return IsText(content) ? "text/plain" : Default;
    }

    public static string FromFile(string path)
    {
        using var file = File.OpenRead(path);
        var head = new byte[512];
        return FromContent(head.AsSpan(0, file.Read(head)));
    }

    public static string? ExtensionOf(string type) =>
        Extensions.Mappings.FirstOrDefault(mapping => mapping.Value == type).Key?.TrimStart('.');

    static bool IsText(ReadOnlySpan<byte> content)
    {
        if (content.Length == 0 || content.Contains((byte)0))
            return false;

        try
        {
            new UTF8Encoding(false, true).GetCharCount(content);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }
}
