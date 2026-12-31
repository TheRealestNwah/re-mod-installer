using ReModInstaller;

namespace ReModInstaller.Tests;

public sealed class Tests : IDisposable
{
    readonly string _root = Directory.CreateTempSubdirectory().FullName;

    public void Dispose() => Directory.Delete(_root, true);

    string Write(string relative, string text)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public void UndoRestoresOriginalsAfterSeveralMods()
    {
        var original = Write("game/ddraw.dll", "original");
        Write("a/ddraw.dll", "mod a");
        Write("a/hires/x.webp", "new");
        Write("a/Skip/y.webp", "excluded");
        Write("b/ddraw.dll", "mod b");
        Write("b/hires/x.webp", "newer");
        var game = Path.Combine(_root, "game");

        Installer.Apply(Path.Combine(_root, "a"), game, "Skip");
        Installer.Apply(Path.Combine(_root, "b"), game);
        Assert.Equal("mod b", File.ReadAllText(original));
        Assert.False(Directory.Exists(Path.Combine(game, "Skip")));

        Installer.Undo(game);
        Assert.Equal("original", File.ReadAllText(original));
        Assert.False(File.Exists(Path.Combine(game, "hires", "x.webp")));
        Assert.False(Directory.Exists(Path.Combine(game, Installer.BackupName)));
    }

    [Fact]
    public void ReadOnlyFilesAndFoldersDoNotBlockInstallOrUndo()
    {
        var original = Write("game/ddraw.dll", "original");
        var shipped = Write("a/hires/x.webp", "new");
        Write("a/ddraw.dll", "mod");
        foreach (var path in new[] { original, shipped, Path.GetDirectoryName(shipped)! })
            File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.ReadOnly);
        var game = Path.Combine(_root, "game");
        var source = Path.Combine(_root, "a");

        Installer.Apply(source, game);
        Installer.Apply(source, game);
        Installer.DeleteTree(source);
        Installer.Undo(game);

        Assert.Equal("original", File.ReadAllText(original));
        Assert.False(File.Exists(Path.Combine(game, "hires", "x.webp")));
        Assert.False(Directory.Exists(Path.Combine(game, Installer.BackupName)));
        File.SetAttributes(original, FileAttributes.Normal); // So the temp folder can be removed.
    }

    [Fact]
    public void LinksDataFoldersAndUndoRemovesOnlyTheLinks()
    {
        var original = Write("game/data/Pl0/a.bin", "original");
        Write("mod/Pl0/a.bin", "changed");
        Write("mod/Pl0/b.bin", "added");
        var game = Path.Combine(_root, "game");
        Directory.CreateDirectory(Path.Combine(game, "Pl0", "empty"));

        Installer.LinkDataFolders(game);
        Installer.Apply(Path.Combine(_root, "mod"), game);
        Assert.Equal("changed", File.ReadAllText(original));

        Installer.Undo(game);
        Assert.Equal("original", File.ReadAllText(original));
        Assert.False(File.Exists(Path.Combine(game, "data", "Pl0", "b.bin")));
        Assert.False(Directory.Exists(Path.Combine(game, "Pl0")));
    }

    [Fact]
    public void SetsLargeAddressAwareAndUndoRestoresTheExe()
    {
        var original = new byte[0x100];
        original[0x3C] = 0x80;
        "PE"u8.CopyTo(original.AsSpan(0x80));
        var exe = Path.Combine(_root, "bio2.exe");
        File.WriteAllBytes(exe, original);

        Installer.MakeLargeAddressAware(_root, "bio2.exe");
        Assert.Equal(0x20, File.ReadAllBytes(exe)[0x80 + 22]);

        Installer.Undo(_root);
        Assert.Equal(original, File.ReadAllBytes(exe));
    }

    [Theory]
    [InlineData(1440, "1230x923", "1280x960", "1")]
    [InlineData(1440, "1920x1440", "1920x1440", "1")]
    [InlineData(923, "1230x923", "1024x768", "0")]
    [InlineData(923, "640x480", "640x480", "0")]
    public void FixesScreenSizeAndTurnsOffAnUnsafeLauncher(int screenHeight, string before, string after, string boot)
    {
        var config = Write("game/config.ini", $"DisplayMode = {before} 0bpp full:0\r\nBootConfig = 1\r\n");
        var game = Path.Combine(_root, "game");

        Installer.FixDisplayMode(game, new System.Drawing.Size(3000, screenHeight));
        Assert.Equal($"DisplayMode = {after} 0bpp full:0\r\nBootConfig = {boot}\r\n", File.ReadAllText(config));
    }

    [Theory]
    [InlineData("[DLL]\r\nHDLoader = 0\r\n", "[DLL]\r\nHDLoader = 1\r\n")]
    [InlineData("[DLL]\r\nX = 1\r\n", "[DLL]\r\nHDLoader = 1\r\nX = 1\r\n")]
    [InlineData("", "[DLL]\r\nHDLoader = 1\r\n")]
    public void TurnsOnTheHdLoader(string before, string after)
    {
        var config = Write("game/config.ini", before);
        Installer.EnableHdLoader(Path.Combine(_root, "game"));
        Assert.Equal(after, File.ReadAllText(config));
    }

    [Fact]
    public async Task FindsBrowserDownloadByChecksum()
    {
        Write("dl/pack.zip", "wrong");
        var right = Write("dl/pack (1).zip", "hello");
        var mod = new Mod("RE1", "x", "https://example.test", File: "pack.zip", Md5: "5d41402abc4b2a76b9719d911017c592");
        Assert.Equal(Path.GetFullPath(right), await Downloader.FindAsync(mod, Path.Combine(_root, "dl")));
        Assert.Null(await Downloader.FindAsync(mod with { Md5 = "0" }, Path.Combine(_root, "dl")));
    }

    [Theory]
    [InlineData("https://www.moddb.com/downloads/start/1", true)]
    [InlineData("https://fmt1.dl.dbolical.com/a.zip", true)]
    [InlineData("https://evilmoddb.com/", false)]
    [InlineData("https://moddb.com.example.test/", false)]
    [InlineData("http://www.moddb.com/", false)]
    public void FollowsOnlyModDbPopups(string url, bool expected) => Assert.Equal(expected, BrowserForm.IsModDb(url));

    [Fact]
    public void ParsesRebirthPage()
    {
        Assert.Equal("https://classicrebirth.com/a?b=1&c=2",
            Downloader.ParseRebirthPage("data-downloadurl=\"https://classicrebirth.com/a?b=1&#038;c=2\""));
        Assert.Throws<InvalidDataException>(() => Downloader.ParseRebirthPage("<html></html>"));
    }

    [Theory]
    // RE3 uses the Classic REbirth inside TeamX's pack: its plugin crashes newer ones.
    [InlineData("RE1", "Classic REbirth|TeamX HD Mod|Seamless HD Project|RE:ENHANCE|RE:ENHANCE HD videos")]
    [InlineData("RE2", "Classic REbirth|TeamX HD Mod|Seamless HD Project|RE:ENHANCE")]
    [InlineData("RE3", "TeamX HD Mod|Seamless HD Project|RE:ENHANCE|RE:ENHANCE HD videos")]
    public void InstallsInOrder(string game, string names) =>
        Assert.Equal(names.Split('|'), Mod.LoadAll().Where(m => m.Game == game).Select(m => m.Name));

    [Fact]
    public void IconLoads() => Assert.NotNull(MainForm.AppIcon.ToBitmap());

    [Fact]
    public void CatalogueLoads() =>
        Assert.All(Mod.LoadAll(), m =>
        {
            Assert.StartsWith("https://", m.Page);
            Assert.Equal(m.File is null, m.Md5 is null);
        });
}
