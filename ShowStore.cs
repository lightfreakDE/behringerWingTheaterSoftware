using System.Text.Json;

namespace WingScenes;

public class ShowStore
{
    readonly string _path;
    readonly object _lock = new();
    static readonly JsonSerializerOptions Opt = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    public Show Show { get; private set; } = new();

    public ShowStore(string path)
    {
        _path = path;
        if (File.Exists(path))
        {
            Show = JsonSerializer.Deserialize<Show>(File.ReadAllText(path), Opt) ?? new Show();
            Backup();
        }
    }

    /// <summary>Beim Programmstart eine Kopie in "backups" ablegen (die letzten 20 bleiben erhalten).</summary>
    void Backup()
    {
        try
        {
            var dir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(_path))!, "backups");
            Directory.CreateDirectory(dir);
            File.Copy(_path, Path.Combine(dir, $"show-{DateTime.Now:yyyyMMdd-HHmmss}.json"), true);
            foreach (var old in Directory.GetFiles(dir, "show-*.json").OrderDescending().Skip(20)) File.Delete(old);
        }
        catch (Exception e) { Console.WriteLine("Sicherungskopie nicht möglich: " + e.Message); }
    }

    public void Replace(Show show)
    {
        lock (_lock)
        {
            Show = show;
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(show, Opt));
            File.Move(tmp, _path, true);
        }
    }
}
