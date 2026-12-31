using System.Diagnostics;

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
        foreach (var file in Directory.EnumerateFiles(originals, "*", SearchOption.AllDirectories))
            if (!file.EndsWith(".tmp"))
            {
                var target = Path.Combine(game, Path.GetRelativePath(originals, file));
                MakeWritable(target);
                File.Copy(file, target, true);
            }

        DeleteTree(backup);
    }
}
