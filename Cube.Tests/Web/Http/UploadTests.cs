using System.Net.Http.Headers;
using Cube.Core;
using Cube.Env;
using Cube.Web.Http;
using Cube.Web.Http.Rules;
using Microsoft.AspNetCore.Http;

namespace Cube.Tests.Web.Http;

public sealed class StoreInvoiceRequest : Request
{
    public override Rule GetRules() => Param.Object(new()
    {
        ["reference"] = Param.String(),
        ["scan"] = new UploadRule().WithMaxSize(Upload.KB),
        ["attachments"] = Param.Array(new UploadRule()).Optional(),
    });
}

public sealed class ImportScanRequest : Request
{
    public override RequestSource GetValidatedSource() => RequestSource.RawBody;

    public override Rule GetRules() => UploadRule.FromRawBody().WithMimeType("application/pdf");
}

public sealed class UploadTests : IDisposable
{
    static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];
    static readonly byte[] Pdf = [.. "%PDF-1.7\n"u8, 0xE2, 0xE3, 0xCF, 0xD3, 0xFF];

    readonly TemporaryFiles temporaryFiles = new();
    readonly string directory = Directory.CreateTempSubdirectory("cube-uploads-").FullName;

    public void Dispose()
    {
        temporaryFiles.Dispose();
        Directory.Delete(directory, true);
    }

    async Task<Request> Multipart(params (string Name, string FileName, byte[] Content)[] files)
    {
        using var form = new MultipartFormDataContent { { new StringContent("INV-001"), "reference" } };
        foreach (var (name, fileName, content) in files)
        {
            var part = new ByteArrayContent(content);
            part.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            part.Headers.ContentDisposition = new ContentDispositionHeaderValue("form-data") { Name = $"\"{name}\"", FileName = $"\"{fileName}\"" };
            form.Add(part);
        }

        var context = new DefaultHttpContext();
        context.Request.Method = "POST";
        context.Request.Path = "/invoices";
        context.Request.ContentType = form.Headers.ContentType!.ToString();
        context.Request.Body = new MemoryStream(await form.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));

        return await TemporaryFiles.WithInstanceAsync(temporaryFiles, async () =>
        {
            var request = await Request.FromHttpContext(context);
            await request.LoadBodyAsync();
            return request;
        });
    }

    [Fact]
    public async Task AMultipartFormGivesItsUploads()
    {
        var request = await Multipart(("scan", "scan.png", Png), ("attachments[]", "a.png", Png), ("attachments[]", "b.png", Png), ("empty", "", []));

        var scan = request.GetUpload("scan")!;
        Assert.Equal(("scan.png", "png", "image/png", 12L), (scan.Filename, scan.Extension, scan.Type, scan.Size));
        Assert.Equal(Png, File.ReadAllBytes(scan.TempName));
        Assert.Equal(["a.png", "b.png"], request.GetUploads("attachments").Select(upload => upload.Filename));
        Assert.Null(request.GetUpload("empty"));
        Assert.Equal("INV-001", request.Post["reference"]);
    }

    [Fact]
    public async Task UploadsAreValidatedWithTheRestOfTheRequest()
    {
        var request = Request.FromRequest<StoreInvoiceRequest>(await Multipart(("scan", "scan.png", Png), ("attachments", "a.png", Png)));

        Assert.True(request.IsValid());
        Assert.Equal("scan.png", request.Validated<Upload>("scan")!.Filename);
        Assert.Equal(["a.png"], request.Validated<List<object?>>("attachments")!.Cast<Upload>().Select(upload => upload.Filename));
    }

    [Fact]
    public async Task AMissingOrTooLargeUploadIsRefused()
    {
        var missing = Request.FromRequest<StoreInvoiceRequest>(await Multipart());
        var tooLarge = Request.FromRequest<StoreInvoiceRequest>(await Multipart(("scan", "scan.png", new byte[2 * Upload.KB])));

        Assert.Equal(["scan is required"], missing.Validate().Children["scan"].Messages);
        Assert.Equal(["Maximum file size is 1 KB got 2 KB"], tooLarge.Validate().Children["scan"].Messages);
    }

    [Fact]
    public async Task AnUploadIsMovedIntoADirectory()
    {
        var scan = (await Multipart(("scan", "scan.png", Png))).GetUpload("scan")!;

        var moved = scan.Move(new Storage(directory), "invoice.png");

        Assert.Equal(Path.Combine(directory, "invoice.png"), moved);
        Assert.Equal(Png, File.ReadAllBytes(moved!));
        Assert.False(File.Exists(scan.TempName));
        Assert.Equal(moved, scan.Move(new Storage(directory)));
        Assert.Null((await Multipart(("scan", "scan.png", Png))).GetUpload("scan")!.Move(new Storage(directory), "invoice.png"));
    }

    [Fact]
    public async Task AnUploadIsMovedIntoStorageByDefault()
    {
        var storage = new Storage(directory);
        var scan = (await Multipart(("scan", "scan.png", Png))).GetUpload("scan")!;

        var moved = Storage.WithInstance(storage, () => scan.Move(newName: "scan.png"));

        Assert.Equal(Path.Combine(directory, "Uploads", "scan.png"), moved);
    }

    [Fact]
    public void ARawBodyKeepsItsBytes()
    {
        var request = Request.FromRequest<ImportScanRequest>(new Request("POST", "/scans", rawBody: Pdf));

        var upload = TemporaryFiles.WithInstance(temporaryFiles, () => request.Validated() as Upload);

        Assert.Equal(("body.pdf", "application/pdf"), (upload!.Filename, upload.Type));
        Assert.Equal(Pdf, File.ReadAllBytes(upload.TempName));
    }

    [Fact]
    public void ARawBodyOfAnotherTypeIsRefused()
    {
        var request = Request.FromRequest<ImportScanRequest>(new Request("POST", "/scans", rawBody: Png));

        Assert.Equal(["File must be of type application/pdf"], TemporaryFiles.WithInstance(temporaryFiles, () => request.Validate().Messages));
    }

    [Theory]
    [InlineData("iVBORw0KGgoAAAAN", true, null)]
    [InlineData("iVBORw0KGgo", true, null)]
    [InlineData("data:image/png;base64,iVBORw0KGgoAAAAN", true, null)]
    [InlineData("data:application/pdf;name=scan.pdf;base64,iVBORw0KGgoAAAAN", false, "The data URI declares [application/pdf] but holds [image/png]")]
    [InlineData("not base64 at all!", false, "value must be a base64 encoded file, or a data URI")]
    public void ABase64FileIsDecoded(string value, bool valid, string? error)
    {
        var result = TemporaryFiles.WithInstance(temporaryFiles, () => UploadRule.FromBase64().Validate(value));

        Assert.Equal(valid, result.IsValid);
        if (valid)
            Assert.Equal(("image/png", "base64.png"), (((Upload)result.Result!).Type, ((Upload)result.Result!).Filename));
        else
            Assert.Equal([error!], result.Messages);
    }

    [Fact]
    public void TemporaryFilesAreDeletedWithTheirScope()
    {
        var files = new TemporaryFiles();
        var path = files.Create();

        files.Dispose();

        Assert.False(File.Exists(path));
    }
}
