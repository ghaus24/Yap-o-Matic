using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using YapOMatic.Core;

namespace YapOMatic.Core.Tests;

public class DownloadsTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "yapomatic-dl-" + Guid.NewGuid());

    sealed class Serve(byte[] body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
    }

    static string Sha(byte[] b) => Convert.ToHexStringLower(SHA256.HashData(b));

    [Fact]
    public async Task Plain_file_is_verified_and_kept()
    {
        var body = "model bytes"u8.ToArray();
        var item = new DownloadItem("Model", "https://example.test/m.bin", Sha(body), body.Length, "models", ["m.bin"]);
        long seen = 0;
        await Downloads.FetchAsync(new HttpClient(new Serve(body)), item, _root, new Progress<long>(n => seen = n), default);
        Assert.Equal(body, File.ReadAllBytes(Path.Combine(_root, "models", "m.bin")));
        Assert.Empty(Directory.GetFiles(Path.Combine(_root, "models"), "*.part"));
    }

    [Fact]
    public async Task Bad_checksum_throws_and_leaves_nothing()
    {
        var item = new DownloadItem("Model", "https://example.test/m.bin", new string('0', 64), 3, "models", ["m.bin"]);
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            Downloads.FetchAsync(new HttpClient(new Serve([1, 2, 3])), item, _root, null, default));
        Assert.Empty(Directory.GetFiles(Path.Combine(_root, "models")));
    }

    [Fact]
    public async Task Zip_keeps_only_the_named_dlls_from_bin()
    {
        using var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, string text) { using var w = new StreamWriter(z.CreateEntry(name).Open()); w.Write(text); }
            Add("pkg/bin/a.dll", "A");
            Add("pkg/lib/a.dll", "wrong one");
            Add("pkg/bin/b.dll", "B");
            Add("pkg/bin/other.dll", "not wanted");
        }
        var body = ms.ToArray();
        var item = new DownloadItem("Libs", "https://example.test/libs.zip", Sha(body), body.Length, "cuda", ["a.dll", "b.dll"], IsZip: true);
        await Downloads.FetchAsync(new HttpClient(new Serve(body)), item, _root, null, default);
        var files = Directory.GetFiles(Path.Combine(_root, "cuda")).Select(Path.GetFileName).Order();
        Assert.Equal(["a.dll", "b.dll"], files);
        Assert.Equal("A", File.ReadAllText(Path.Combine(_root, "cuda", "a.dll")));
    }

    [Fact]
    public void Missing_is_Whisper_with_an_NVIDIA_card_and_Parakeet_without()
    {
        Assert.Equal([Downloads.LargeModel, Downloads.Vad, Downloads.CudaRuntime, Downloads.Cublas], Downloads.Missing(true, (_, _) => false));
        Assert.Equal([.. Downloads.Parakeet, Downloads.Vad], Downloads.Missing(false, (_, _) => false));
        Assert.Equal([Downloads.Cublas], Downloads.Missing(true, (_, f) => f != "cublasLt64_13.dll"));
        Assert.Empty(Downloads.Missing(false, (_, _) => true));
    }

    [Fact]
    public void The_full_size_Whisper_file_from_before_0_47_is_used_until_the_8_bit_one_is_there()
    {
        // A PC updated from an older version has only the full file: the 8-bit one is wanted, the full one loaded meanwhile.
        Func<string, bool> onlyFull = f => f == Downloads.FullWhisperFile;
        Assert.Contains(Downloads.LargeModel, Downloads.Missing(true, (_, f) => f != Downloads.LargeModel.Files[0]));
        Assert.Equal(Downloads.FullWhisperFile, Downloads.WhisperFile(Downloads.LargeModel.Files[0], onlyFull));
        // An old settings file names the full file; once it's deleted the 8-bit one is downloaded and loaded.
        Assert.Equal(Downloads.LargeModel.Files[0], Downloads.WhisperFile(Downloads.FullWhisperFile, f => f == Downloads.LargeModel.Files[0]));
        Assert.Equal(Downloads.FullWhisperFile, Downloads.WhisperFile(Downloads.FullWhisperFile, _ => true));
        Assert.Equal("mine.bin", Downloads.WhisperFile("mine.bin", _ => false));
    }

    [Fact]
    public void ModelFile_is_where_the_engine_looks_for_it()
    {
        Assert.Equal("silero_vad.onnx", Path.GetFileName(Downloads.ModelFile(Downloads.Vad, "silero_vad.onnx")));
        Assert.Equal(Path.GetFullPath(Path.Combine("m", "silero_vad.onnx")), Path.GetFullPath(Path.Combine("m", Downloads.ModelFile(Downloads.Vad, "silero_vad.onnx"))));
        Assert.Equal(Path.Combine(ParakeetTranscriber.Folder, "tokens.txt"), Downloads.ModelFile(Downloads.Parakeet[^1], "tokens.txt"));
    }

    [Fact]
    public void RemoveRetired_deletes_the_small_Whisper_model_and_the_full_one_once_the_8_bit_one_is_there()
    {
        var models = Directory.CreateDirectory(Path.Combine(_root, "models")).FullName;
        var (small, large) = (Path.Combine(models, "ggml-small.en.bin"), Path.Combine(models, Downloads.FullWhisperFile));
        File.WriteAllText(small, "x");
        File.WriteAllText(large, "x");
        Assert.Equal([small], Downloads.RemoveRetired(_root));
        Assert.False(File.Exists(small));
        Assert.True(File.Exists(large)); // the only Whisper model there is
        Assert.Empty(Downloads.RemoveRetired(_root));
        var eightBit = Path.Combine(models, Downloads.LargeModel.Files[0]);
        File.WriteAllText(eightBit, "x");
        Assert.Equal([large], Downloads.RemoveRetired(_root));
        Assert.True(File.Exists(eightBit));
    }

    [Fact]
    public void Install_root_is_the_folder_above_current_with_Update_exe()
    {
        var current = Directory.CreateDirectory(Path.Combine(_root, "Yap-o-Matic", "current")).FullName;
        Assert.Null(Downloads.InstallRoot(current)); // no Update.exe: not a Velopack install
        File.WriteAllText(Path.Combine(_root, "Yap-o-Matic", "Update.exe"), "");
        Assert.Equal(Path.Combine(_root, "Yap-o-Matic"), Downloads.InstallRoot(current + Path.DirectorySeparatorChar));
        Assert.Null(Downloads.InstallRoot(Path.Combine(_root, "Yap-o-Matic"))); // a dev build's bin folder isn't "current"
    }

    [Fact]
    public void Legacy_downloads_move_to_the_new_folder_without_overwriting()
    {
        var legacy = Path.Combine(_root, "Local", "YapOMatic");
        var app = Path.Combine(_root, "Roaming", "YapOMatic");
        Directory.CreateDirectory(Path.Combine(legacy, "models"));
        File.WriteAllText(Path.Combine(legacy, "models", "m.bin"), "old model");
        Directory.CreateDirectory(Path.Combine(legacy, "cuda"));
        Directory.CreateDirectory(Path.Combine(app, "cuda")); // already there: stays, and the old one stays behind
        File.WriteAllText(Path.Combine(app, "config.json"), "{}"); // the settings already there
        Directory.CreateDirectory(Path.Combine(legacy, "current")); // the app installed there: not moved

        Assert.Equal(["models"], Downloads.MoveLegacy(legacy, app));
        Assert.Equal("old model", File.ReadAllText(Path.Combine(app, "models", "m.bin")));
        Assert.True(Directory.Exists(Path.Combine(legacy, "cuda")));

        Assert.True(Directory.Exists(Path.Combine(legacy, "current")));
        Directory.Delete(Path.Combine(legacy, "cuda"));
        Directory.Delete(Path.Combine(legacy, "current"));
        Assert.Empty(Downloads.MoveLegacy(legacy, app));
        Assert.False(Directory.Exists(legacy)); // empty: removed
        Assert.Empty(Downloads.MoveLegacy(legacy, app)); // nothing there any more
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}
