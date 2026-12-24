using System.IO.Compression;
using System.Security.Cryptography;

namespace YapOMatic.Core;

/// <summary>
/// A file fetched on first run: a plain file, or a zip from which only <see cref="ZipEntries"/>
/// (DLL names, taken from its bin folder) are kept.
/// </summary>
public sealed record DownloadItem(string Title, string Url, string Sha256, long Size, string TargetFolder, string[] Files, bool IsZip = false)
{
    public string[] ZipEntries => IsZip ? Files : [];
}

/// <summary>What Yap-o-Matic downloads on first run, all pinned to exact files and SHA-256.</summary>
public static class Downloads
{
    /// <summary>
    /// Where downloads were kept before 0.38: %LOCALAPPDATA%\YapOMatic, now Velopack's install folder. Velopack's
    /// Setup empties it when installing; a dev build may still find downloads there.
    /// </summary>
    public static string LegacyRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "YapOMatic");

    /// <summary>
    /// Where models, CUDA files and debug recordings are kept: %APPDATA%\YapOMatic, with the settings. Not in
    /// Velopack's install folder (%LOCALAPPDATA%\YapOMatic), which running Setup again deletes whole.
    /// </summary>
    public static string Root => SettingsStore.DefaultDirectory;

    /// <summary>
    /// The Velopack install folder <paramref name="exeDirectory"/> is in: Velopack runs the app from
    /// {install}\current with Update.exe beside that folder. Null when it isn't installed that way.
    /// </summary>
    public static string? InstallRoot(string exeDirectory)
    {
        var dir = new DirectoryInfo(Path.TrimEndingDirectorySeparator(exeDirectory));
        if (!dir.Name.Equals("current", StringComparison.OrdinalIgnoreCase) || dir.Parent is not { } parent) return null;
        return File.Exists(Path.Combine(parent.FullName, "Update.exe")) ? parent.FullName : null;
    }

    /// <summary>The folders downloads were kept in under <see cref="LegacyRoot"/>.</summary>
    static readonly string[] LegacyEntries = ["models", "cuda", "debug"];

    /// <summary>
    /// Moves the download folders in <paramref name="legacy"/> (models, cuda, debug; nothing else, as it's also
    /// the install folder) into <paramref name="root"/>, each only where <paramref name="root"/> has none of that
    /// name yet, then deletes <paramref name="legacy"/> if that left it empty. A rename, not a copy: it throws if the two are on different drives (a redirected
    /// Roaming folder), leaving the files where they are. Returns the entries moved.
    /// </summary>
    public static List<string> MoveLegacy(string legacy, string root)
    {
        var moved = new List<string>();
        if (!Directory.Exists(legacy) || Path.GetFullPath(legacy).Equals(Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase)) return moved;
        Directory.CreateDirectory(root);
        foreach (var name in LegacyEntries)
        {
            var entry = Path.Combine(legacy, name);
            var target = Path.Combine(root, name);
            if (!Directory.Exists(entry) || Path.Exists(target)) continue;
            Directory.Move(entry, target);
            moved.Add(name);
        }
        if (!Directory.EnumerateFileSystemEntries(legacy).Any()) Directory.Delete(legacy);
        return moved;
    }

    public static string ModelsFolder => Path.Combine(Root, "models");
    public static string CudaFolder => Path.Combine(Root, "cuda");

    // whisper.cpp's 8-bit file: on 224 real dictations as accurate as the full one at half the size and
    // 0.7 GB less graphics memory.
    public static readonly DownloadItem LargeModel = new("Speech model (Whisper large-v3-turbo)",
        "https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-large-v3-turbo-q8_0.bin",
        "317eb69c11673c9de1e1f0d459b253999804ec71ac4c23c17ecf5fbe24e259a1", 874_188_075, "models", ["ggml-large-v3-turbo-q8_0.bin"]);

    /// <summary>
    /// The full-size Whisper file downloaded before 0.47.0 (1.6 GB). The first start after the update offers
    /// the 8-bit one in its place; it stays in use until that's downloaded, then <see cref="RemoveRetired"/> deletes it.
    /// </summary>
    public const string FullWhisperFile = "ggml-large-v3-turbo.bin";

    /// <summary>
    /// The Whisper file to load: the one the settings name if it's there, else whichever of the 8-bit
    /// and the full-size file is (a settings file from before 0.47.0 names the full one, a new one the
    /// 8-bit one, and either PC may have only the other).
    /// </summary>
    public static string WhisperFile(string configured, Func<string, bool> have) =>
        have(configured) ? configured : new[] { LargeModel.Files[0], FullWhisperFile }.FirstOrDefault(have) ?? configured;

    public static readonly DownloadItem Vad = new("Voice detection (Silero VAD)",
        "https://raw.githubusercontent.com/snakers4/silero-vad/bfdc0193023f121ea5b3cc7b176dbed570a68a59/src/silero_vad/data/silero_vad.onnx",
        "1a153a22f4509e292a94e67d6f9b85e8deb25b4988682b7e174c65279d8788e3", 2_327_524, "models", ["silero_vad.onnx"]);

    // NVIDIA's official redistributable archives (CUDA Toolkit EULA, Attachment A).
    public static readonly DownloadItem CudaRuntime = new("NVIDIA CUDA runtime",
        "https://developer.download.nvidia.com/compute/cuda/redist/cuda_cudart/windows-x86_64/cuda_cudart-windows-x86_64-13.5.37-archive.zip",
        "ef9747b13bd2c2c199a5f2756b56c94d0b5acf04556ce95ef4649122ee9b752a", 2_742_330, "cuda", ["cudart64_13.dll"], IsZip: true);

    public static readonly DownloadItem Cublas = new("NVIDIA cuBLAS",
        "https://developer.download.nvidia.com/compute/cuda/redist/libcublas/windows-x86_64/libcublas-windows-x86_64-13.10.0.20-archive.zip",
        "468d90ff5680fd08fd9130e6e443c6e0c934f2f98b6ae4189960b9d9039e8969", 426_404_439, "cuda", ["cublas64_13.dll", "cublasLt64_13.dll"], IsZip: true);

    // sherpa-onnx's int8 export of NVIDIA Parakeet TDT 0.6B v3 (CC-BY-4.0), pinned to one commit.
    const string ParakeetUrl = "https://huggingface.co/csukuangfj/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8/resolve/ed5d745623472f97cfc2e6c2916ee248798fc5a8/";
    static readonly string ParakeetFolder = Path.Combine("models", ParakeetTranscriber.Folder);

    /// <summary>
    /// The Parakeet speech model: fetched on first run on a PC without an NVIDIA graphics card (it's the
    /// only engine there), from Settings when it's picked on one with.
    /// </summary>
    public static readonly DownloadItem[] Parakeet =
    [
        new("Parakeet speech model (encoder)", ParakeetUrl + "encoder.int8.onnx",
            "1afbe69c1ffdabee94755f42e4daf1d93549131a3da11356bda84fcef0f2c479", 652_282_294, ParakeetFolder, ["encoder.int8.onnx"]),
        new("Parakeet speech model (decoder)", ParakeetUrl + "decoder.int8.onnx",
            "0222a86147299d4dee90edf95b6d13827edb42ad8b7c9cf0b2582f030937c0b5", 11_845_274, ParakeetFolder, ["decoder.int8.onnx"]),
        new("Parakeet speech model (joiner)", ParakeetUrl + "joiner.int8.onnx",
            "cbd02f3696e9944970111fb439d9c3fd365a80374565f13f2b9c7007d253fc98", 6_355_277, ParakeetFolder, ["joiner.int8.onnx"]),
        new("Parakeet speech model (tokens)", ParakeetUrl + "tokens.txt",
            "d58544679ea4bc6ac563d1f545eb7d474bd6cfa467f0a6e2c1dc1c7d37e3c35d", 93_939, ParakeetFolder, ["tokens.txt"]),
    ];

    /// <summary>An NVIDIA driver is installed (its CUDA driver DLL is in System32).</summary>
    public static bool HasNvidiaDriver() => File.Exists(Path.Combine(Environment.SystemDirectory, "nvcuda.dll"));

    /// <summary>
    /// Items still missing. <paramref name="have"/> answers whether a file is already available
    /// (next to the exe, in a dev checkout, or in <see cref="Root"/>).
    /// </summary>
    public static List<DownloadItem> Missing(bool nvidiaGpu, Func<DownloadItem, string, bool> have)
    {
        // Whisper with its CUDA files, or Parakeet for the processor.
        var wanted = nvidiaGpu ? new[] { LargeModel, Vad, CudaRuntime, Cublas } : [.. Parakeet, Vad];
        return wanted.Where(i => i.Files.Any(f => !have(i, f))).ToList();
    }

    /// <summary>Where an item's file sits under the models folder: Parakeet's are in a subfolder of it.</summary>
    public static string ModelFile(DownloadItem item, string file) =>
        Path.Combine(Path.GetRelativePath("models", item.TargetFolder), file);

    /// <summary>
    /// Deletes downloads this version no longer uses from <paramref name="root"/>: the small Whisper model
    /// (0.5 GB) that ran on the processor before 0.14.0, and the full-size Whisper model (1.6 GB) once the
    /// 8-bit one that replaced it in 0.47.0 is there. Returns what it deleted.
    /// </summary>
    public static List<string> RemoveRetired(string root)
    {
        var removed = new List<string>();
        var models = Path.Combine(root, "models");
        var retired = new List<string> { Path.Combine(models, "ggml-small.en.bin") };
        if (File.Exists(Path.Combine(models, LargeModel.Files[0]))) retired.Add(Path.Combine(models, FullWhisperFile));
        foreach (var file in retired)
            try
            {
                if (File.Exists(file)) { File.Delete(file); removed.Add(file); }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // in use or protected: next start
        return removed;
    }

    /// <summary>
    /// Downloads one item into <paramref name="root"/>\TargetFolder, verifying SHA-256 before
    /// anything is kept. Reports bytes received. Throws on a bad checksum; nothing is left behind.
    /// shortcut: no resume; an interrupted download starts over.
    /// </summary>
    public static async Task FetchAsync(HttpClient http, DownloadItem item, string root, IProgress<long>? progress, CancellationToken ct)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, item.TargetFolder)).FullName;
        var part = Path.Combine(folder, Path.GetFileName(new Uri(item.Url).LocalPath) + ".part");
        try
        {
            using (var response = await http.GetAsync(item.Url, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                response.EnsureSuccessStatusCode();
                await using var source = await response.Content.ReadAsStreamAsync(ct);
                await using var file = File.Create(part);
                using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[1 << 20];
                long total = 0;
                int n;
                while ((n = await source.ReadAsync(buffer, ct)) > 0)
                {
                    sha.AppendData(buffer, 0, n);
                    await file.WriteAsync(buffer.AsMemory(0, n), ct);
                    total += n;
                    progress?.Report(total);
                }
                var hash = Convert.ToHexStringLower(sha.GetHashAndReset());
                if (hash != item.Sha256)
                    throw new InvalidDataException($"{item.Title}: the download is damaged or changed (SHA-256 {hash}, expected {item.Sha256}).");
            }

            if (!item.IsZip)
            {
                File.Move(part, Path.Combine(folder, item.Files[0]), overwrite: true);
                return;
            }
            using var zip = ZipFile.OpenRead(part);
            foreach (var name in item.ZipEntries)
            {
                var entry = zip.Entries.FirstOrDefault(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase)
                                                            && e.FullName.Contains("/bin/", StringComparison.OrdinalIgnoreCase))
                            ?? throw new InvalidDataException($"{name} is missing from {item.Title}.");
                entry.ExtractToFile(Path.Combine(folder, name), overwrite: true);
            }
        }
        finally
        {
            if (File.Exists(part)) File.Delete(part);
        }
    }
}
