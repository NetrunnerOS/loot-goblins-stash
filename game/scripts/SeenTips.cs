using System.Text.Json;
using Godot;

namespace LGS.Game;

/// <summary>Remembers which tips the player has read. It counts for every save on this computer.</summary>
public sealed class SeenTips
{
    private readonly HashSet<string> _read = [];
    private bool _off;

    public SeenTips()
    {
        try
        {
            if (File.Exists(FilePath) && JsonSerializer.Deserialize<Saved>(File.ReadAllText(FilePath)) is { Read: not null } saved)
            {
                _off = saved.Off;
                _read.UnionWith(saved.Read);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            GD.PushWarning($"The tips that were read are not known: {ex.Message}");
        }
    }

    private static string FilePath => Path.Combine(GameData.UserFolder, "tips.json");

    /// <summary>True for a tip that should still be shown.</summary>
    public bool IsNew(string id) => !_off && !_read.Contains(id);

    public void Read(string id)
    {
        _read.Add(id);
        Save();
    }

    public void TurnOff()
    {
        _off = true;
        Save();
    }

    /// <summary>Shows every tip once more.</summary>
    public void StartOver()
    {
        _off = false;
        _read.Clear();
        Save();
    }

    private void Save()
    {
        try
        {
            File.WriteAllText(FilePath, JsonSerializer.Serialize(new Saved(_off, [.. _read.Order(StringComparer.Ordinal)])));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning($"The tips that were read were not saved: {ex.Message}");
        }
    }

    private sealed record Saved(bool Off, string[] Read);
}
