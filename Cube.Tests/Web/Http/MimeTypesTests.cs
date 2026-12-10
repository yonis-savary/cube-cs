using Cube.Web.Http;

namespace Cube.Tests.Web.Http;

public sealed class MimeTypesTests
{
    [Theory]
    [InlineData("track.flac", "audio/flac")]
    [InlineData("track.ogg", "audio/ogg")]
    [InlineData("track.mp3", "audio/mpeg")]
    [InlineData("catalog.css", "text/css")]
    [InlineData("track.unknown", MimeTypes.Default)]
    public void AFileNameIsTypedByItsExtension(string fileName, string type) =>
        Assert.Equal(type, MimeTypes.FromFileName(fileName));

    [Theory]
    [InlineData(new byte[] { 0x66, 0x4C, 0x61, 0x43, 0x00, 0x00, 0x00, 0x22 }, "audio/flac")]
    [InlineData(new byte[] { 0x4F, 0x67, 0x67, 0x53, 0x00, 0x02 }, "audio/ogg")]
    [InlineData(new byte[] { 0x49, 0x44, 0x33, 0x04, 0x00 }, "audio/mpeg")]
    public void AnAudioContentIsTypedByItsSignature(byte[] content, string type) =>
        Assert.Equal(type, MimeTypes.FromContent(content));

    [Fact]
    public void AFlacFileIsServedAsAudio() =>
        Assert.Equal("audio/flac", Response.File("/music/track.flac").GetHeader("Content-Type"));
}
