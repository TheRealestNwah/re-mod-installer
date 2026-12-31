namespace ReModInstaller;

public class MainForm : Form
{
    readonly Mod[] _mods = Mod.LoadAll();
    readonly ComboBox _game = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, AccessibleName = "Game" };
    readonly TextBox _folder = new() { Dock = DockStyle.Fill, PlaceholderText = "Game folder", AccessibleName = "Game folder" };
    readonly Button _browse = new() { Text = "&Browse...", AutoSize = true };
    readonly CheckedListBox _list = new() { Dock = DockStyle.Fill, CheckOnClick = true, AccessibleName = "Mods" };
    readonly Button _install = new() { Text = "&Install", AutoSize = true };
    readonly Button _undo = new() { Text = "&Undo all mods", AutoSize = true };
    readonly TextBox _log = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, AccessibleName = "Progress" };

    /// <summary>For title bars and the taskbar; the .exe gets the same file through the project.</summary>
    public static Icon AppIcon { get; } = new(typeof(MainForm).Assembly.GetManifestResourceStream("app.ico")!);

    public MainForm()
    {
        Text = "RE Mod Installer";
        Icon = AppIcon;
        ClientSize = new Size(560, 440);
        AutoScaleMode = AutoScaleMode.Font;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 5, Padding = new Padding(8) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        foreach (var height in new[] { 0f, 0f, 40f, 0f, 60f })
            layout.RowStyles.Add(height == 0 ? new RowStyle(SizeType.AutoSize) : new RowStyle(SizeType.Percent, height));

        layout.Controls.Add(_game, 0, 0);
        layout.SetColumnSpan(_game, 2);
        layout.Controls.Add(_folder, 0, 1);
        layout.Controls.Add(_browse, 1, 1);
        layout.Controls.Add(_list, 0, 2);
        layout.SetColumnSpan(_list, 2);
        layout.Controls.Add(_undo, 0, 3);
        layout.Controls.Add(_install, 1, 3);
        layout.Controls.Add(_log, 0, 4);
        layout.SetColumnSpan(_log, 2);
        Controls.Add(layout);

        _game.SelectedIndexChanged += (_, _) =>
        {
            _list.Items.Clear();
            foreach (var mod in _mods.Where(m => m.Game == (string)_game.SelectedItem!))
                _list.Items.Add(mod, true);
        };
        _game.Items.AddRange(_mods.Select(m => m.Game).Distinct().ToArray<object>());
        _game.SelectedIndex = 0;

        _browse.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog();
            if (dialog.ShowDialog(this) == DialogResult.OK) _folder.Text = dialog.SelectedPath;
        };
        _install.Click += async (_, _) => await RunAsync(InstallAsync);
        _undo.Click += async (_, _) => await RunAsync(dir => Task.Run(() => Installer.Undo(dir)));
    }

    async Task InstallAsync(string dir)
    {
        var mods = _list.CheckedItems.Cast<Mod>().ToArray();
        var cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ReModInstaller", "cache");
        var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

        // Collect every archive first, so a missing one never leaves a half-modded game.
        var archives = new List<(Mod Mod, string Path)>();
        var missing = new List<Mod>();
        foreach (var mod in mods.Where(m => m.File is not null))
        {
            Log($"Looking for {mod.File} in {downloads}...");
            var found = await Task.Run(() => Downloader.FindAsync(mod, downloads));
            if (found is null) missing.Add(mod);
            else archives.Add((mod, found));
        }
        foreach (var (mod, step) in missing.Select((m, i) => (m, i + 1)))
        {
            Log($"Opening the download page for {mod.Name}...");
            using var browser = new BrowserForm(mod, step, missing.Count);
            if (browser.ShowDialog(this) != DialogResult.OK)
                throw new InvalidOperationException("Stopped before changing the game. Press Install to continue.");
            archives.Add((mod, browser.ArchivePath!));
        }
        foreach (var mod in mods.Where(m => m.File is null))
            archives.Add((mod, await Downloader.GetRebirthAsync(mod, cache, Log)));

        var screenSize = Screen.FromControl(this).Bounds.Size;
        var launcherOff = false;
        if (mods.Any(m => m.Game == "RE2"))
            await Task.Run(() =>
            {
                Installer.LinkDataFolders(dir);
                Installer.MakeLargeAddressAware(dir, "bio2.exe");
                launcherOff = Installer.FixDisplayMode(dir, screenSize);
            });

        // Catalogue order decides which mod wins when two ship the same file.
        foreach (var (mod, archive) in archives.OrderBy(a => Array.IndexOf(mods, a.Mod)))
        {
            var temp = Path.Combine(cache, "unpack-" + Guid.NewGuid());
            try
            {
                Log($"Installing {mod.Name}...");
                await Installer.ExtractAsync(archive, temp);
                await Task.Run(() => Installer.Apply(temp, dir, mod.Exclude));
            }
            finally
            {
                if (Directory.Exists(temp)) Installer.DeleteTree(temp);
            }
        }
        if (mods.Any(m => m.Game == "RE1"))
            await Task.Run(() => Installer.EnableHdLoader(dir));
        if (mods.Any(m => m.Game == "RE1" && m.Name == "Seamless HD Project"))
            Log("When the game starts, tick [DEV] Seamless HD Project in the Mod Selection box.");
        if (launcherOff)
            Log("This screen's size would crash the game from its launcher, so the launcher is turned off " +
                "(BootConfig = 0 in config.ini).");
    }

    async Task RunAsync(Func<string, Task> action)
    {
        var dir = _folder.Text.Trim();
        if (!Mod.IsGameFolder((string)_game.SelectedItem!, dir))
        {
            MessageBox.Show(this, $"That folder does not contain the {_game.SelectedItem} executable.", Text);
            return;
        }
        Control[] inputs = [_game, _folder, _browse, _list, _install, _undo];
        foreach (var control in inputs) control.Enabled = false;
        try
        {
            await action(dir);
            Log("Done.");
        }
        catch (Exception e)
        {
            Log("Failed: " + e.Message);
        }
        finally
        {
            foreach (var control in inputs) control.Enabled = true;
        }
    }

    void Log(string line) => _log.AppendText(line + Environment.NewLine);
}
