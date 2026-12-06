using System.IO;
using System.Net.Http;

namespace CameraTune.Vision;

/// <summary>
/// Resolves ONNX model paths under Assets/Models, with optional Hugging Face re-download.
/// </summary>
public static class ModelAssetLocator
{
    public const string PalmModelFileName = "palm_detection_mediapipe_2023feb.onnx";
    public const string HandPoseModelFileName = "handpose_estimation_mediapipe_2023feb.onnx";

    private const string PalmUrl =
        "https://huggingface.co/opencv/opencv_zoo/resolve/main/models/palm_detection_mediapipe/palm_detection_mediapipe_2023feb.onnx";

    private const string HandPoseUrl =
        "https://huggingface.co/opencv/opencv_zoo/resolve/main/models/handpose_estimation_mediapipe/handpose_estimation_mediapipe_2023feb.onnx";

    public static string ModelsDirectory
    {
        get
        {
            var baseDir = AppContext.BaseDirectory;
            return Path.Combine(baseDir, "Assets", "Models");
        }
    }

    public static string PalmModelPath => Path.Combine(ModelsDirectory, PalmModelFileName);
    public static string HandPoseModelPath => Path.Combine(ModelsDirectory, HandPoseModelFileName);

    public static bool ModelsPresent()
        => File.Exists(PalmModelPath) && File.Exists(HandPoseModelPath);

    public static async Task EnsureModelsAsync(CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(ModelsDirectory);

        if (!File.Exists(PalmModelPath))
            await DownloadAsync(PalmUrl, PalmModelPath, cancellationToken).ConfigureAwait(false);

        if (!File.Exists(HandPoseModelPath))
            await DownloadAsync(HandPoseUrl, HandPoseModelPath, cancellationToken).ConfigureAwait(false);
    }

    private static async Task DownloadAsync(string url, string destPath, CancellationToken cancellationToken)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var tmp = destPath + ".download";
        await using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            await response.Content.CopyToAsync(fs, cancellationToken).ConfigureAwait(false);
        }

        if (File.Exists(destPath))
            File.Delete(destPath);
        File.Move(tmp, destPath);
    }
}
