using System.Net;
using System.Net.Http.Headers;

namespace QwentexMobile;

public sealed record ModelDownloadProgress(
    string FileName,
    long BytesReceived,
    long? TotalBytes,
    int FileNumber,
    int FileCount);

/// <summary>
/// Downloads the SmolVLM 500M Q8_0 model and its matching Q8_0 vision projector.
/// Files are saved in app-private storage and partial downloads can resume.
/// </summary>
public sealed class QwenModelManager
{
    public const string ModelFileName = "SmolVLM-500M-Instruct-Q8_0.gguf";
    public const string ProjectorFileName = "mmproj-SmolVLM-500M-Instruct-Q8_0.gguf";

    private const string ModelUrl =
        "https://huggingface.co/ggml-org/SmolVLM-500M-Instruct-GGUF/resolve/main/SmolVLM-500M-Instruct-Q8_0.gguf";
    private const string ProjectorUrl =
        "https://huggingface.co/ggml-org/SmolVLM-500M-Instruct-GGUF/resolve/main/mmproj-SmolVLM-500M-Instruct-Q8_0.gguf";

    private static readonly HttpClient Http = new(new HttpClientHandler
    {
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
        AllowAutoRedirect = true
    })
    {
        Timeout = Timeout.InfiniteTimeSpan
    };

    public string ModelDirectory => Path.Combine(FileSystem.AppDataDirectory, "Models");
    public string ModelPath => Path.Combine(ModelDirectory, ModelFileName);
    public string ProjectorPath => Path.Combine(ModelDirectory, ProjectorFileName);
    public bool IsInstalled => File.Exists(ModelPath) && new FileInfo(ModelPath).Length > 0
                            && File.Exists(ProjectorPath) && new FileInfo(ProjectorPath).Length > 0;

    public async Task InstallAsync(
        IProgress<ModelDownloadProgress>? progress,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(ModelDirectory);
        await DownloadAsync(ModelUrl, ModelPath, 1, progress, cancellationToken);
        await DownloadAsync(ProjectorUrl, ProjectorPath, 2, progress, cancellationToken);
    }

    private async Task DownloadAsync(
        string url,
        string targetPath,
        int fileNumber,
        IProgress<ModelDownloadProgress>? progress,
        CancellationToken cancellationToken)
    {
        if (File.Exists(targetPath) && new FileInfo(targetPath).Length > 0)
            return;

        var partialPath = targetPath + ".partial";
        Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);

        var offset = File.Exists(partialPath) ? new FileInfo(partialPath).Length : 0L;
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("Qwentex-iOS/2.5");
        if (offset > 0)
            request.Headers.Range = new RangeHeaderValue(offset, null);

        using var response = await Http.SendAsync(
            request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

        if (offset > 0 && response.StatusCode != HttpStatusCode.PartialContent)
        {
            response.Dispose();
            File.Delete(partialPath);
            await DownloadAsync(url, targetPath, fileNumber, progress, cancellationToken);
            return;
        }

        response.EnsureSuccessStatusCode();
        var append = offset > 0 && response.StatusCode == HttpStatusCode.PartialContent;
        if (!append) offset = 0;

        var totalBytes = response.Content.Headers.ContentRange?.Length;
        if (totalBytes is null && response.Content.Headers.ContentLength is long length)
            totalBytes = offset + length;

        await using var input = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var output = new FileStream(
            partialPath,
            append ? FileMode.Append : FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            128 * 1024,
            useAsync: true);

        var buffer = new byte[128 * 1024];
        var received = offset;
        int read;
        while ((read = await input.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            received += read;
            progress?.Report(new ModelDownloadProgress(
                Path.GetFileName(targetPath), received, totalBytes, fileNumber, 2));
        }

        await output.FlushAsync(cancellationToken);
        await output.DisposeAsync();

        var actualLength = new FileInfo(partialPath).Length;
        if (actualLength == 0 || (totalBytes is > 0 && actualLength != totalBytes.Value))
            throw new IOException($"The download of {Path.GetFileName(targetPath)} is incomplete. Tap download again to resume.");

        File.Move(partialPath, targetPath, overwrite: true);
        progress?.Report(new ModelDownloadProgress(
            Path.GetFileName(targetPath), actualLength, totalBytes ?? actualLength, fileNumber, 2));
    }
}
