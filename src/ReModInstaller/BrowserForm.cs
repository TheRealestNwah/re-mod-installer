using System.Diagnostics;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ReModInstaller;

/// <summary>Shows a mod's page. The user clicks Download; the file is checked when it arrives.</summary>
public class BrowserForm : Form
{
    readonly Mod _mod;
    readonly WebView2 _web = new() { Dock = DockStyle.Fill };
    readonly TextBox _help = new()
    {
        Dock = DockStyle.Top, Multiline = true, ReadOnly = true, Height = 56, AccessibleName = "What to do",
    };

    public string? ArchivePath { get; private set; }

    public BrowserForm(Mod mod, int step, int steps)
    {
        _mod = mod;
        Icon = MainForm.AppIcon;
        Text = $"Download {step} of {steps}: {mod.Game} {mod.Name}";
        ClientSize = new Size(1000, 700);
        AutoScaleMode = AutoScaleMode.Font;
        StartPosition = FormStartPosition.CenterParent;
        _help.Text = $"Click the red \"Download now\" button for {mod.File} and ignore any ads. " +
            "This window closes by itself once the file has arrived and been checked.";
        Controls.Add(_web);
        Controls.Add(_help);
        Load += async (_, _) => await StartAsync();
    }

    /// <summary>Popups are mostly ads, so only ModDB and its download servers are followed.</summary>
    public static bool IsModDb(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
        new[] { "moddb.com", "dbolical.com" }.Any(d => uri.Host == d || uri.Host.EndsWith("." + d));

    async Task StartAsync()
    {
        try
        {
            var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ReModInstaller", "webview");
            await _web.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(userDataFolder: data));
            _web.CoreWebView2.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                if (IsModDb(e.Uri)) _web.CoreWebView2.Navigate(e.Uri);
            };
            _web.CoreWebView2.DownloadStarting += (_, e) => Watch(e.DownloadOperation);
            _web.CoreWebView2.Navigate(_mod.Page);
        }
        catch (Exception e) when (!IsDisposed)
        {
            // Typically a missing WebView2 runtime. A download made in the normal browser is still picked up.
            _help.Text = $"The built-in browser could not start ({e.Message}). Download {_mod.File} in your own " +
                "browser, close this window and press Install again.";
            Process.Start(new ProcessStartInfo(_mod.Page) { UseShellExecute = true });
        }
    }

    void Watch(CoreWebView2DownloadOperation download) => download.StateChanged += async (_, _) =>
    {
        if (IsDisposed) return;
        if (download.State == CoreWebView2DownloadState.Interrupted)
            _help.Text = "The download stopped. Click Download now again.";
        if (download.State != CoreWebView2DownloadState.Completed) return;
        try
        {
            _help.Text = "Checking the file...";
            var path = download.ResultFilePath;
            var matches = await Task.Run(() => Downloader.MatchesAsync(_mod, path));
            if (IsDisposed) return;
            if (!matches)
            {
                _help.Text = $"That was not the expected {_mod.File} (or the mod has a newer version than this app knows). Try the download again.";
                return;
            }
            ArchivePath = path;
            DialogResult = DialogResult.OK;
        }
        catch (Exception e)
        {
            if (!IsDisposed) _help.Text = "Could not check the file: " + e.Message;
        }
    };
}
