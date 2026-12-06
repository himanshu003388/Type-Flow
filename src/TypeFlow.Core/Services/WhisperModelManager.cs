using System.IO;
using System.Net.Http;
using TypeFlow.Core.Models;
using System.Security.Cryptography;

namespace TypeFlow.Core.Services;

public sealed record WhisperModelSpec(
    string Id,
    string DisplayName,
    string FileName,
    string SizeLabel,
    string Description,
    string DownloadUrl,
    long SizeBytes,
    string Sha256);

public sealed record ModelDownloadProgress(long BytesDownloaded, long? TotalBytes)
{
    public double? Percent => TotalBytes is > 0 ? Math.Clamp(BytesDownloaded * 100.0 / TotalBytes.Value, 0, 100) : null;
}

public sealed class WhisperModelManager
{
    public static IReadOnlyList<WhisperModelSpec> Catalog { get; } =
    [
        new(
            "ggml-base-q5_1",
            "Fast Quantized — English + Hinglish (Recommended)",
            "ggml-base-q5_1.bin",
            "~60 MB",
            "Quickest balanced English & Hinglish pack (~170 MB RAM).",
            "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base-q5_1.bin",
            59707625, "422f1ae452ade6f30a004d7e5c6a43195e4433bc370bf23fac9cc591f01a8898"),
        new(
            "ggml-tiny-q5_1",
            "Ultra-Fast Quantized — Best for Old PCs",
            "ggml-tiny-q5_1.bin",
            "~32 MB",
            "Sub-second offline voice typing (~110 MB RAM).",
            "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-tiny-q5_1.bin",
            32152673, "818710568da3ca15689e31a743197b520007872ff9576237bda97bd1b469c3d7"),
        new(
            "ggml-base",
            "Balanced Full — English + Hinglish",
            "ggml-base.bin",
            "~142 MB",
            "Full-precision mix of speed and accuracy (~250 MB RAM).",
            "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base.bin",
            147951465, "60ed5bc3dd14eea856493d334349b405782ddcaf0028d4b5df4088345fba2efe"),
        new(
            "ggml-tiny",
            "Light Full — English + Hinglish",
            "ggml-tiny.bin",
            "~75 MB",
            "Compact full-precision multilingual pack (~150 MB RAM).",
            "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-tiny.bin",
            77691713, "be07e048e1e599ad46341c8d2a135645097a538221678b7acdd1b1919c6e1b21"),
        new(
            "ggml-small-q5_1",
            "High Accuracy Quantized — English + Hinglish",
            "ggml-small-q5_1.bin",
            "~181 MiB",
            "Larger multilingual model for clearer Hindi and mixed dictation. Slower on CPU than the base pack.",
            "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small-q5_1.bin",
            190085487, "ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb"),
        new(
            "ggml-small",
            "High Accuracy — English + Hinglish (Slow on CPU)",
            "ggml-small.bin",
            "~466 MB",
            "Most accurate offline pack, slow on dual-core CPUs (~600 MB RAM).",
            "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small.bin",
            487601967, "1be3a9b2063867b937e64e2ec7483364a79917e157fa98c5d94b5c1fffea987b"),
        new(
            "ggml-tiny.en",
            "Light & Fast — English Only",
            "ggml-tiny.en.bin",
            "~75 MB",
            "Fast option if you only dictate in English.",
            "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-tiny.en.bin",
            77704715, "921e4cf8686fdd993dcd081a5da5b6c365bfde1162e72b08d75ac75289920b1f"),
        new(
            "ggml-base.en",
            "Balanced — English Only",
            "ggml-base.en.bin",
            "~142 MB",
            "Good English-only balance (~250 MB RAM).",
            "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base.en.bin",
            147964211, "a03779c86df3323075f5e796cb2ce5029f00ec8869eee3fdfb897afe36c6d002"),
        new(
            "ggml-small.en",
            "High Accuracy — English Only (Slow on CPU)",
            "ggml-small.en.bin",
            "~466 MB",
            "Most accurate English-only pack, slow on CPUs (~600 MB RAM).",
            "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small.en.bin",
            487614201, "c6138d6d58ecc8322097e0f987c32f1be8bb0a18532a3f88f734d1bbf9c41e5d")
    ];

    private readonly AppPaths _paths;
    private readonly HttpClient _http;

    public WhisperModelManager(AppPaths paths, HttpClient http)
    {
        _paths = paths;
        _http = http;
    }

    public static readonly string[] MultilingualModelFallbackOrder =
    [
        "ggml-base-q5_1",
        "ggml-tiny-q5_1",
        "ggml-base",
        "ggml-tiny",
        "ggml-small-q5_1",
        "ggml-small"
    ];

    public static bool IsHeavyCpuModel(string? modelId)
        => string.Equals(modelId, "ggml-small", StringComparison.OrdinalIgnoreCase) ||
           string.Equals(modelId, "ggml-small-q5_1", StringComparison.OrdinalIgnoreCase) ||
           string.Equals(modelId, "ggml-small.en", StringComparison.OrdinalIgnoreCase);

    public static WhisperModelSpec FindSpec(string? modelId)
    {
        return Catalog.FirstOrDefault(m => string.Equals(m.Id, modelId, StringComparison.OrdinalIgnoreCase))
            ?? Catalog[0];
    }

    public string GetModelFilePath(string modelId)
    {
        var spec = FindSpec(modelId);
        return Path.Combine(_paths.ModelsDirectory, spec.FileName);
    }

    public bool IsModelDownloaded(string modelId)
    {
        var file = new FileInfo(GetModelFilePath(modelId));
        return file.Exists && file.Length == FindSpec(modelId).SizeBytes;
    }

    public string? ResolveActiveModelId(AppSettings settings, out string? errorMessage)
    {
        string activeModelId = FindSpec(settings.LocalModelId).Id;
        if (AppSettings.RequiresMultilingualModel(settings.Language) &&
            activeModelId.EndsWith(".en", StringComparison.OrdinalIgnoreCase))
        {
            string? fallbackMultilingual = MultilingualModelFallbackOrder
                .FirstOrDefault(id => IsModelDownloaded(id));

            if (fallbackMultilingual is not null)
            {
                activeModelId = fallbackMultilingual;
            }
            else
            {
                errorMessage =
                    $"Model '{activeModelId}' is English-only and cannot transcribe Hinglish/Hindi. Download 'Fast Quantized (English + Hinglish)' in Voice & Setup.";
                return null;
            }
        }

        if (!IsModelDownloaded(activeModelId))
        {
            string? anyDownloaded = MultilingualModelFallbackOrder
                .FirstOrDefault(id => IsModelDownloaded(id));

            if (anyDownloaded is not null &&
                string.Equals(activeModelId, "ggml-base-q5_1", StringComparison.OrdinalIgnoreCase))
            {
                activeModelId = anyDownloaded;
            }
            else
            {
                var spec = FindSpec(activeModelId);
                errorMessage =
                    $"Offline model '{spec.DisplayName}' is not downloaded yet. Open Settings -> Voice & Setup to download it ({spec.SizeLabel}).";
                return null;
            }
        }

        errorMessage = null;
        return activeModelId;
    }

    public async Task<string> DownloadModelAsync(
        string modelId,
        IProgress<ModelDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        _paths.EnsureDirectoriesExist();
        var spec = FindSpec(modelId);
        string finalPath = Path.Combine(_paths.ModelsDirectory, spec.FileName);
        string tempPath = finalPath + "." + Guid.NewGuid().ToString("N") + ".downloading";

        try
        {
            using var response = await _http.GetAsync(
                spec.DownloadUrl,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            long? totalBytes = response.Content.Headers.ContentLength;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using (var destination = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                byte[] buffer = new byte[81920];
                long totalRead = 0;
                int read;
                while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    hash.AppendData(buffer, 0, read);
                    totalRead += read;
                    progress?.Report(new ModelDownloadProgress(totalRead, totalBytes));
                }
            }

            if (!Convert.ToHexString(hash.GetHashAndReset()).Equals(spec.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The downloaded voice pack is incomplete or damaged. Download it again.");

            File.Move(tempPath, finalPath, overwrite: true);
            return finalPath;
        }
        catch
        {
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { }
            }

            throw;
        }
    }

    public bool DeleteModel(string modelId)
    {
        string path = GetModelFilePath(modelId);
        if (!File.Exists(path))
        {
            return false;
        }

        File.Delete(path);
        return true;
    }
}
