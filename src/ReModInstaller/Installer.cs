using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace ReModInstaller;

/// <summary>Copies mod files into a game folder, keeping what is needed to undo it.</summary>
public static class Installer
{
    public const string BackupName = "_mod_backup";

    public static async Task ExtractAsync(string archive, string dir)
    {
        Directory.CreateDirectory(dir);
        // Windows' bsdtar reads zip and 7z and refuses paths that leave the target folder.
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "tar.exe")) { CreateNoWindow = true };
        foreach (var arg in new[] { "-xf", archive, "-C", dir }) info.ArgumentList.Add(arg);
        using var tar = Process.Start(info)!;
        await tar.WaitForExitAsync();
        if (tar.ExitCode != 0) throw new InvalidDataException($"Could not unpack {Path.GetFileName(archive)}.");
    }

    // Some mod archives and game copies carry read-only flags, which block overwriting and deleting.
    static void MakeWritable(string path)
    {
        if (File.Exists(path) || Directory.Exists(path))
            File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);
    }

    public static void DeleteTree(string dir)
    {
        foreach (var entry in Directory.EnumerateFileSystemEntries(dir, "*", SearchOption.AllDirectories))
            MakeWritable(entry);
        MakeWritable(dir);
        Directory.Delete(dir, true);
    }

    /// <summary>
    /// Some RE2 copies keep these folders under data, but the patched game and the mods expect them
    /// beside the .exe. Folder links (junctions) make both paths the same folder.
    /// </summary>
    public static void LinkDataFolders(string game)
    {
        foreach (var name in new[] { "Common", "Pl0", "Pl1" })
        {
            var source = Path.Combine(game, "data", name);
            var link = Path.Combine(game, name);
            if (!Directory.Exists(source)) continue;
            if (Directory.Exists(link))
            {
                // Keep anything with files in it; empty folders are leftovers from an undo.
                if (Directory.EnumerateFiles(link, "*", SearchOption.AllDirectories).Any()) continue;
                Directory.Delete(link, true);
            }

            var backup = Path.Combine(game, BackupName);
            Directory.CreateDirectory(backup);
            File.AppendAllLines(Path.Combine(backup, "links.txt"), [name]);
            // .NET can only make symbolic links, which need administrator rights; junctions do not.
            using var mklink = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{source}\"")
                { CreateNoWindow = true })!;
            mklink.WaitForExit();
            if (mklink.ExitCode != 0) throw new IOException($"Could not link {name} to data\\{name}.");
        }
    }

    /// <summary>
    /// Lets a 32-bit game use 4 GB instead of 2, which HD textures need. Goes through Apply, so undo restores it.
    /// </summary>
    public static void MakeLargeAddressAware(string game, string exe)
    {
        var bytes = File.ReadAllBytes(Path.Combine(game, exe));
        // The PE header's offset is stored at 0x3C; its flags sit 22 bytes into the header.
        var header = bytes.Length > 0x40 ? BitConverter.ToInt32(bytes, 0x3C) : -1;
        if (header < 0 || header > bytes.Length - 24 || BitConverter.ToUInt32(bytes, header) != 0x4550)
            throw new InvalidDataException($"{exe} is not a Windows program.");
        if ((bytes[header + 22] & 0x20) != 0) return;

        bytes[header + 22] |= 0x20;
        Replace(game, exe, bytes);
    }

    static readonly string[] SafeModes =
        ["640x480", "800x600", "1024x768", "1280x960", "1440x1080", "1600x1200", "1920x1080", "1920x1440", "2560x1440", "3840x2160"];

    /// <summary>
    /// RE:ENHANCE's renderer can crash on startup with an odd saved screen size. The Classic REbirth launcher
    /// saves the largest 4:3 size that fits the screen, so on an unusual screen (a laptop, a remote session)
    /// it is also turned off. Returns true when that happened.
    /// </summary>
    public static bool FixDisplayMode(string game, Size screen)
    {
        var path = Path.Combine(game, "config.ini");
        if (!File.Exists(path)) return false;
        // Latin-1 maps every byte to one character, so the rest of the file is written back unchanged.
        var text = File.ReadAllText(path, Encoding.Latin1);
        var mode = Regex.Match(text, @"(?m)^DisplayMode = (\d+)x(\d+)");
        if (!mode.Success) return false;

        var saved = $"{mode.Groups[1].Value}x{mode.Groups[2].Value}";
        var launcherUnsafe = !SafeModes.Contains($"{screen.Height * 4 / 3}x{screen.Height}");
        var target = SafeModes.Contains(saved) ? saved : "1280x960";
        if (launcherUnsafe && int.Parse(target.Split('x')[1]) >= screen.Height)
            target = SafeModes.LastOrDefault(m =>
            {
                var size = m.Split('x').Select(int.Parse).ToArray();
                return size[0] * 3 == size[1] * 4 && size[1] < screen.Height;
            }) ?? "640x480";

        var fixedText = text[..mode.Index] + $"DisplayMode = {target}" + text[(mode.Index + mode.Length)..];
        if (launcherUnsafe) fixedText = Regex.Replace(fixedText, "(?m)^BootConfig = 1", "BootConfig = 0");
        if (fixedText != text) Replace(game, "config.ini", Encoding.Latin1.GetBytes(fixedText));
        return launcherUnsafe;
    }

    /// <summary>Classic REbirth 1.1.4 for RE1 loads HD textures itself, but ships with that switched off.</summary>
    public static void EnableHdLoader(string game)
    {
        var path = Path.Combine(game, "config.ini");
        var text = File.Exists(path) ? File.ReadAllText(path, Encoding.Latin1) : "";
        var fixedText =
            Regex.IsMatch(text, @"(?m)^HDLoader = ") ? Regex.Replace(text, @"(?m)^HDLoader = \d", "HDLoader = 1")
            : Regex.IsMatch(text, @"(?m)^\[DLL\]") ? Regex.Replace(text, @"(?m)^\[DLL\]", "[DLL]\r\nHDLoader = 1")
            : text + "[DLL]\r\nHDLoader = 1\r\n";
        if (fixedText != text) Replace(game, "config.ini", Encoding.Latin1.GetBytes(fixedText));
    }

    /// <summary>Overwrites one file in the game folder through Apply, so undo restores it.</summary>
    static void Replace(string game, string name, byte[] bytes)
    {
        var temp = Directory.CreateTempSubdirectory().FullName;
        try
        {
            File.WriteAllBytes(Path.Combine(temp, name), bytes);
            Apply(temp, game);
        }
        finally
        {
            DeleteTree(temp);
        }
    }

    public static void Apply(string source, string game, string? exclude = null)
    {
        var backup = Path.Combine(game, BackupName);
        var originals = Path.Combine(backup, "files");
        var addedList = Path.Combine(backup, "added.txt");
        Directory.CreateDirectory(originals);
        var added = File.Exists(addedList)
            ? new HashSet<string>(File.ReadAllLines(addedList), StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            if (exclude is not null && relative.StartsWith(exclude + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                continue;

            var target = Path.Combine(game, relative);
            var original = Path.Combine(originals, relative);
            // Record before overwriting, so an interrupted install can still be undone.
            if (!added.Contains(relative) && !File.Exists(original))
            {
                if (File.Exists(target))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(original)!);
                    // Copy then rename: a half-written backup must never look complete.
                    File.Copy(target, original + ".tmp", true);
                    File.Move(original + ".tmp", original);
                }
                else
                {
                    File.AppendAllLines(addedList, [relative]);
                    added.Add(relative);
                }
            }
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            MakeWritable(target);
            File.Copy(file, target, true);
        }
    }

    public static void Undo(string game)
    {
        var backup = Path.Combine(game, BackupName);
        if (!Directory.Exists(backup)) throw new InvalidOperationException("Nothing to undo in this folder.");

        var addedList = Path.Combine(backup, "added.txt");
        if (File.Exists(addedList))
            foreach (var relative in File.ReadAllLines(addedList))
            {
                var target = Path.Combine(game, relative);
                MakeWritable(target);
                File.Delete(target); // Missing files are ignored if their folder exists.
            }

        var originals = Path.Combine(backup, "files");
        Directory.CreateDirectory(originals);
        foreach (var file in Directory.EnumerateFiles(originals, "*", SearchOption.AllDirectories))
            if (!file.EndsWith(".tmp"))
            {
                var target = Path.Combine(game, Path.GetRelativePath(originals, file));
                MakeWritable(target);
                File.Copy(file, target, true);
            }

        // Last, because the paths above go through them. Removing a link leaves its target alone.
        var links = Path.Combine(backup, "links.txt");
        if (File.Exists(links))
            foreach (var name in File.ReadAllLines(links))
            {
                var link = new DirectoryInfo(Path.Combine(game, name));
                if (link.Exists && link.Attributes.HasFlag(FileAttributes.ReparsePoint)) link.Delete();
            }

        DeleteTree(backup);
    }
}
