using Cube.Env;
using Cube.Env.Logging;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Cube.Web.Http;

public sealed class Upload
{
    public const long KB = 1024;
    public const long MB = 1024 * KB;
    public const long GB = 1024 * MB;

    string? movedTo;

    public Upload(string inputName, string filename, string type, string tempName, long size)
    {
        InputName = inputName;
        Filename = filename;
        Extension = Path.GetExtension(filename).TrimStart('.');
        Type = type;
        TempName = tempName;
        Size = size;
    }

    public string InputName { get; }

    public string Filename { get; }

    public string Extension { get; }

    public string Type { get; }

    public string TempName { get; }

    public long Size { get; }

    public static async Task<Upload> FromFormFile(IFormFile file, TemporaryFiles? temporaryFiles = null, CancellationToken cancellation = default)
    {
        temporaryFiles ??= TemporaryFiles.Instance;
        var tempName = temporaryFiles.Create("cube-upload-");

        await using (var target = File.OpenWrite(tempName))
            await file.CopyToAsync(target, cancellation);

        return new Upload(NormalizeInputName(file.Name), file.FileName, file.ContentType ?? MimeTypes.Default, tempName, file.Length);
    }

    public static Upload FromContent(byte[] content, string inputName = "uploads", string? filename = null, TemporaryFiles? temporaryFiles = null)
    {
        temporaryFiles ??= TemporaryFiles.Instance;
        var tempName = temporaryFiles.Create("cube-upload-");
        File.WriteAllBytes(tempName, content);

        var type = MimeTypes.FromContent(content);
        filename ??= MimeTypes.ExtensionOf(type) is { } extension ? $"{inputName}.{extension}" : inputName;

        return new Upload(inputName, filename, type, tempName, content.LongLength);
    }

    public static string NormalizeInputName(string name) => name.EndsWith("[]") ? name[..^2] : name;

    public string? Move(string? directory = null, string? newName = null, Logger? logger = null) =>
        Move(Storage.Instance.Child(directory ?? "Uploads"), newName, logger);

    public string? Move(Storage destination, string? newName = null, Logger? logger = null)
    {
        if (movedTo is not null)
            return movedTo;

        newName ??= $"{DateTimeOffset.UtcNow.ToUnixTimeSeconds()}-{Guid.NewGuid():N}";
        var target = destination.GetPath(newName);
        var directory = destination.Root;

        if (File.Exists(target))
            return Fail($"[{target}] already exists", directory, logger);

        try
        {
            File.Move(TempName, target);
        }
        catch (IOException exception)
        {
            return Fail(exception.Message, directory, logger);
        }
        catch (UnauthorizedAccessException exception)
        {
            return Fail(exception.Message, directory, logger);
        }

        return movedTo = target;
    }

    public byte[] ReadAllBytes() => File.ReadAllBytes(movedTo ?? TempName);

    string? Fail(string reason, string directory, Logger? logger)
    {
        logger ??= Logger.Instance;
        logger.LogError("Could not move file {Path} ({Size} bytes) into {Destination}: {Reason}", TempName, Size, directory, reason);
        return null;
    }
}
