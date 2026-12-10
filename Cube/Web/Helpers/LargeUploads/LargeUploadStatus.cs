namespace Cube.Web.Helpers.LargeUploads;

public enum LargeUploadStatus
{
    Ok,
    InvalidChunk,
    TooLarge,
    MissingChunks,
}
