using YapOMatic.Core;

namespace YapOMatic;

/// <summary>
/// First run: explains what will be downloaded and from where, then fetches it with progress.
/// Everything is checked against a pinned SHA-256 before it is kept.
/// </summary>
sealed class SetupForm : Form
{
    readonly List<DownloadItem> _items;
    readonly ProgressBar _bar = new() { Width = 460, Height = 18, Maximum = 1000 };
    readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(460, 0) };
    readonly Button _go = new() { Text = "Download", AutoSize = true };
    readonly Button _quit = new() { Text = "Quit", AutoSize = true };
    CancellationTokenSource? _cts;

    public bool Completed { get; private set; }

    /// <param name="later">The app can start without these: the second button says Later instead of Quit.</param>
    public SetupForm(List<DownloadItem> items, bool gpu, string? why = null, bool later = false)
    {
        _items = items;
        if (later) _quit.Text = "Later";
        Text = "Yap-o-Matic setup";
        Icon = AppIcons.App();
        Font = SystemFonts.MessageBoxFont;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var total = items.Sum(i => i.Size);
        const string once = "They're downloaded once, from their official sources, and checked before use.";
        var intro = why is not null ? why + " " + once
            : gpu ? "Yap-o-Matic needs a few files before it can start. " + once
            : "Yap-o-Matic needs a few files before it can start. No NVIDIA graphics card was found, so it uses the Parakeet speech " +
              "engine, which runs on the processor. " + once;
        var list = string.Join(Environment.NewLine, items.Select(i => $"•  {i.Title}  ({Mb(i.Size)}, from {new Uri(i.Url).Host})"));

        var stack = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Padding = new Padding(16), Dock = DockStyle.Fill };
        stack.Controls.Add(new Label { Text = intro, AutoSize = true, MaximumSize = new Size(460, 0) });
        stack.Controls.Add(new Label { Text = list, AutoSize = true, MaximumSize = new Size(460, 0), Margin = new Padding(0, 10, 0, 0) });
        stack.Controls.Add(new Label
        {
            Text = $"Total {Mb(total)}. Saved in {Downloads.Root}.", AutoSize = true, MaximumSize = new Size(460, 0),
            ForeColor = SystemColors.GrayText, Margin = new Padding(0, 10, 0, 10),
        });
        stack.Controls.Add(_bar);
        stack.Controls.Add(_status);
        var buttons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 12, 0, 0) };
        buttons.Controls.AddRange([_go, _quit]);
        stack.Controls.Add(buttons);
        Controls.Add(stack);
        AcceptButton = _go;

        _go.Click += async (_, _) => await RunAsync();
        _quit.Click += (_, _) => Close();
        FormClosing += (_, _) => _cts?.Cancel();
    }

    async Task RunAsync()
    {
        _go.Enabled = false;
        _cts = new CancellationTokenSource();
        using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("YapOMatic");
        long total = _items.Sum(i => i.Size), done = 0;
        try
        {
            foreach (var item in _items)
            {
                var before = done;
                _status.Text = $"Downloading {item.Title}…";
                var progress = new Progress<long>(n =>
                {
                    _bar.Value = (int)Math.Min(1000, (before + n) * 1000 / Math.Max(1, total));
                    _status.Text = $"Downloading {item.Title}… {Mb(before + n)} of {Mb(total)}";
                });
                await Downloads.FetchAsync(http, item, Downloads.Root, progress, _cts.Token);
                done += item.Size;
                Log.Info($"Downloaded {item.Title}");
            }
            Completed = true;
            Close();
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested)
        {
            // closed while downloading
        }
        catch (Exception ex)
        {
            Log.Error("First-run download failed", ex);
            _status.Text = "Download failed: " + ex.Message;
            _go.Text = "Try again";
            _go.Enabled = true;
        }
    }

    static string Mb(long bytes) => bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB" : $"{Math.Max(1, bytes >> 20)} MB";
}
