using Cube.Web.Http;

namespace Cube.Web.Helpers.LargeUploads;

public sealed record LargeUploadResult(LargeUploadStatus Status, Upload? Upload = null);
