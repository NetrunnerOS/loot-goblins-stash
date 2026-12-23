using System.Text.Json;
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
    /// <summary>Raise this, and convert older saves, when a change would misread them.</summary>
    public const int Version = 1;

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

    private string BackupPath => _path + ".bak";

    /// <summary>Loads the saved game, or starts a new one, and saves it after every change.</summary>
    /// <exception cref="SaveException">There is a save but it cannot be read. It is left untouched.</exception>
    public Campaign Open()
    {
        var campaign = File.Exists(_path) || File.Exists(BackupPath) ? Load() : new Campaign(_catalog, _tuning);
        campaign.Changed += () => Save(campaign);
        return campaign;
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

    /// <summary>Falls back to the backup when the save is missing or damaged.</summary>
    public Campaign Load()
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

    private Campaign Read(string path)
    {
        var contents = JsonSerializer.Deserialize<Contents>(File.ReadAllText(path), LgsJson.Options);
        if (contents?.Version > Version)
        {
            throw new SaveException("This save is from a newer version of the game.");
        }

        return contents is { Version: Version, Campaign: { } state }
            ? new Campaign(state, _catalog, _tuning)
            : throw new JsonException("Not a saved game.");
    }
}
