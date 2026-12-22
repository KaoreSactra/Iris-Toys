using System.IO;
using System.Text.Json;

namespace IrisToys;

public sealed class ZonesSettings
{
    public const int MaxGap = 48;

    public List<Layout> Layouts { get; set; } = Templates.All();
    public string Active { get; set; } = Templates.Focus().Name;
    public int Gap { get; set; } = 8;

    public Layout ActiveLayout => Layouts.FirstOrDefault(l => l.Name == Active) ?? Layouts[0];

    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "IrisToys", "zones.json");

    public static bool Exists => File.Exists(FilePath);

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static ZonesSettings Load()
    {
        ImportFromIrisZones();
        if (!File.Exists(FilePath)) return new ZonesSettings();
        try
        {
            var loaded = JsonSerializer.Deserialize<ZonesSettings>(File.ReadAllText(FilePath), Json) ?? new ZonesSettings();
            loaded.Sanitize();
            return loaded;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // Guarda o arquivo ilegível antes que o próximo salvamento o sobrescreva.
            try { File.Copy(FilePath, FilePath + ".bak", true); } catch (IOException) { }
            return new ZonesSettings();
        }
    }

    /// <summary>Traz o arquivo do nome antigo do app (Iris Zones).</summary>
    private static void ImportFromIrisZones()
    {
        var old = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "IrisZones", "settings.json");
        if (File.Exists(FilePath) || !File.Exists(old)) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.Copy(old, FilePath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, Json));
        File.Move(temp, FilePath, true);
    }

    private void Sanitize()
    {
        static bool Valid(Zone z) =>
            z.W > 0 && z.H > 0 && z.X >= 0 && z.Y >= 0 && z.X + z.W <= 1.001 && z.Y + z.H <= 1.001;

        Layouts = (Layouts ?? [])
            .Where(l => l is not null && !string.IsNullOrWhiteSpace(l.Name) && l.Zones is { Count: > 0 }
                        && l.Zones.All(z => z is not null && Valid(z)))
            .DistinctBy(l => l.Name)
            .ToList();
        if (Layouts.Count == 0) Layouts = Templates.All();
        Gap = Math.Clamp(Gap, 0, MaxGap);
        Active = ActiveLayout.Name;
    }
}
