using System.Text.Json;

namespace ReModInstaller;

public record Mod(string Game, string Name, string Page, string? Exclude = null, string? File = null, string? Md5 = null)
{
    public override string ToString() => Name;

    public static Mod[] LoadAll()
    {
        using var stream = typeof(Mod).Assembly.GetManifestResourceStream("mods.json")!;
        return JsonSerializer.Deserialize<Mod[]>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    }

    /// <summary>True if the folder holds that game's executable.</summary>
    public static bool IsGameFolder(string game, string dir)
    {
        string[] exes = game switch
        {
            "RE1" => ["Bio.exe", "Biohazard.exe"],
            "RE2" => ["bio2.exe"],
            "RE3" => ["BIOHAZARD(R) 3 PC.exe"],
            _ => []
        };
        return exes.Any(e => System.IO.File.Exists(Path.Combine(dir, e)));
    }
}
