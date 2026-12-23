using System.Text.Json;
using System.Text.Json.Nodes;
using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Save;

public sealed class SaveException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// One saved game on disk. Each save replaces the last in a single step and keeps the one before
/// as <c>.bak</c>, so a crash or power cut while saving never costs more than the latest change.
/// </summary>
public sealed class SaveFile
{
    /// <summary>Raise this, and add a step to <see cref="Upgrade"/>, when a change would misread older saves.</summary>
    public const int Version = 2;

    private readonly string _path;
    private readonly CatalogBundle _catalog;
    private readonly Tuning _tuning;

    public SaveFile(string path, CatalogBundle catalog, Tuning tuning)
    {
        _path = Path.GetFullPath(path);
        _catalog = catalog;
        _tuning = tuning;
    }

    private sealed record Contents(int Version, CampaignState? Campaign);

    /// <param name="Path">The file it was read from.</param>
    private sealed record Loaded(Campaign Campaign, int Version, string Path);

    private string BackupPath => _path + ".bak";

    /// <summary>
    /// Loads the saved game, or starts a new one, and saves it after every change. A save from an older version of the game
    /// is converted, and a copy of the old file stays beside it.
    /// </summary>
    /// <exception cref="SaveException">There is a save but it cannot be read. It is left untouched.</exception>
    public Campaign Open()
    {
        if (!File.Exists(_path) && !File.Exists(BackupPath))
        {
            return Follow(new Campaign(_catalog, _tuning));
        }

        var loaded = Find();
        if (loaded.Version < Version)
        {
            File.Copy(loaded.Path, FreeName($"version-{loaded.Version}"));
            Save(loaded.Campaign);
        }

        return Follow(loaded.Campaign);
    }

    /// <summary>Starts a new game and saves it after every change. The old one stays beside it, and must not be played on.</summary>
    /// <returns>The new game, and the name of the file that now holds the old one, or null when nothing was saved.</returns>
    public (Campaign Campaign, string? OldGame) StartOver()
    {
        var old = FreeName("old");

        // The backup goes along, because the save itself may be damaged.
        var files = new[] { (From: _path, To: old), (From: BackupPath, To: old + ".bak") }.Where(file => File.Exists(file.From)).ToArray();
        foreach (var (from, to) in files)
        {
            File.Move(from, to);
        }

        var campaign = new Campaign(_catalog, _tuning);
        Save(campaign);
        return (Follow(campaign), files.Length > 0 ? Path.GetFileName(files[0].To) : null);
    }

    public void Save(Campaign campaign)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = _path + ".tmp";
        using (var stream = File.Create(temporary))
        {
            JsonSerializer.Serialize(stream, new Contents(Version, campaign.ToState()), LgsJson.Options);
            stream.Flush(flushToDisk: true);
        }

        if (File.Exists(_path))
        {
            File.Move(_path, BackupPath, overwrite: true);
        }

        File.Move(temporary, _path, overwrite: true);
    }

    /// <summary>Falls back to the backup when the save is missing or damaged. Older versions are converted, but not on disk.</summary>
    public Campaign Load() => Find().Campaign;

    private Campaign Follow(Campaign campaign)
    {
        campaign.Changed += () => Save(campaign);
        return campaign;
    }

    /// <summary>A file beside the save that does not exist yet, such as <c>game-old.save</c> or <c>game-old-2.save</c>.</summary>
    private string FreeName(string tag)
    {
        var name = Path.Combine(Path.GetDirectoryName(_path)!, $"{Path.GetFileNameWithoutExtension(_path)}-{tag}");
        var extension = Path.GetExtension(_path);
        var path = name + extension;
        for (var number = 2; File.Exists(path) || File.Exists(path + ".bak"); number++)
        {
            path = $"{name}-{number}{extension}";
        }

        return path;
    }

    private Loaded Find()
    {
        try
        {
            return Read(_path);
        }
        catch (Exception ex) when (IsDamage(ex) && File.Exists(BackupPath))
        {
            try
            {
                return Read(BackupPath);
            }
            catch (Exception backup) when (IsDamage(backup))
            {
                throw new SaveException($"The save and its backup cannot be read: {ex.Message}", ex);
            }
        }
        catch (Exception ex) when (IsDamage(ex))
        {
            throw new SaveException($"The save cannot be read: {ex.Message}", ex);
        }
    }

    private static bool IsDamage(Exception ex) => ex is JsonException or DataValidationException or FileNotFoundException;

    private Loaded Read(string path)
    {
        if (JsonNode.Parse(File.ReadAllText(path)) is not JsonObject save || save["version"] is not JsonValue number ||
            !number.TryGetValue<int>(out var version))
        {
            throw new JsonException("Not a saved game.");
        }

        if (version > Version)
        {
            throw new SaveException("This save is from a newer version of the game.");
        }

        if (version < 1 || save["campaign"] is not JsonObject campaign)
        {
            throw new JsonException("Not a saved game.");
        }

        Upgrade(campaign, version);
        var state = campaign.Deserialize<CampaignState>(LgsJson.Options)!;
        return new Loaded(new Campaign(state, _catalog, _tuning), version, path);
    }

    /// <summary>
    /// Takes a game one version further at a time. Keep every step as it is: write out what was true then, and do not use
    /// anything from the catalog or the rules, because those change. A new field whose default suits older games needs no step.
    /// </summary>
    private static void Upgrade(JsonObject campaign, int version)
    {
        if (version < 2)
        {
            // Every goblin could be picked before they had to be earned, and nobody loses one.
            campaign["unlocked"] = new JsonArray("PRY_RAT", "HOBGOBLIN");
        }
    }
}
