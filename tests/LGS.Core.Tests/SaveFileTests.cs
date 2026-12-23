using System.Text.Json;
using LGS.Cli;
using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.ProcGen;
using LGS.Save;

namespace LGS.Core.Tests;

public sealed class SaveFileTests : IDisposable
{
    private static readonly string DataRoot = Path.Combine(RepoPaths.Root(), "data");
    private static readonly CatalogBundle Catalog = CatalogLoader.LoadFromDirectory(DataRoot);
    private static readonly Tuning Balance =
        TuningLoader.LoadFromFile(Path.Combine(DataRoot, "tuning", "balance.json"));

    private readonly string _folder = Directory.CreateTempSubdirectory("lgs-save-").FullName;

    private string SavePath => Path.Combine(_folder, "saves", "game.json");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private Campaign Open() => new SaveFile(SavePath, Catalog, Balance).Open();

    private static string Text(Campaign campaign) => JsonSerializer.Serialize(campaign.ToState(), LgsJson.Options);

    private (int ExitCode, string Output) Play(params string[] steps)
    {
        var output = new StringWriter { NewLine = "\n" };
        return (GameCommand.Run([SavePath, .. steps], DataRoot, output), output.ToString());
    }

    [Fact]
    public void EveryChange_IsOnDiskAtOnce_AndComesBackTheSame()
    {
        var campaign = Open();
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 987654321012);
        Check();
        var run = campaign.Run!;
        run.Take(
            new ItemInstance("a", "071", ConditionTier.BATTLE_WORN)
            {
                CurseState = new CurseState(true, new() { ["GRID_LOCK:0"] = new CurseChannelState(1.5, 2.25) }),
            },
            SackArea.MAIN,
            new GridPoint(0, 0),
            90);
        Check();
        run.Take(
            new ItemInstance("b", "046") { AffixTier = 2, Identified = true, Wrap = ItemWrap.CLOTH },
            SackArea.SECRET_POCKET,
            new GridPoint(1, 0),
            0);
        run.Drop("b", new GridPoint(3, 4));
        Check();
        campaign.Hurt(7, new TaxStatus());
        run.MarkSpotted();
        Check();
        run.KeepFloor(new FloorState(
            [
                new SquadSnapshot(2, 12.5, [.. Enum.GetValues<HeroClassId>().Select(id =>
                    new HeroSnapshot(id, 50, new WorldPoint(1, 2.5), 90, 70)
                    {
                        Alert = HeroState.INVESTIGATE, LastKnown = new WorldPoint(3, 4), OnRoute = 7,
                    })]),
            ],
            new HuntedGoblin(new WorldPoint(5, 6), new Stamina(40, 0, true)))
        {
            Monsters =
            [
                new MonsterSnapshot(MonsterMood.ANGRY, new WorldPoint(1, 2), true)
                {
                    Anchor = new WorldPoint(3, 4), Seconds = 1.5, NextHitSeconds = 0.5,
                },
            ],
            Traps = [new WorldPoint(7, 8)],
            Hazards =
            [
                new FloorHazard(HazardKind.TAR, new WorldPoint(9, 10), 12.5) { Caught = ["hero0.MAGE", "monster1"] },
                new FloorHazard(HazardKind.WIRE, new WorldPoint(1, 1), null),
            ],
        });
        Check();
        run.Receive("002", new GridPoint(3, 4));
        run.SendHome(["a"]);
        Check();
        campaign.Leave(FloorExit.DOWN, new TaxStatus());
        Check();
        campaign.Leave(FloorExit.HOME, new TaxStatus());
        Check();

        void Check() => Assert.Equal(Text(campaign), Text(Open()));
    }

    [Fact]
    public void LoadedRun_RebuildsTheSameFloors_WithTakenLootKnown()
    {
        var file = new SaveFile(SavePath, Catalog, Balance);
        file.Save(new Campaign(new CampaignState(0, 80, 0, 1, [], null), Catalog, Balance));
        var campaign = file.Open();
        campaign.StartRun(GoblinVariantId.HOARDER, 1, 5);
        var floors = Floors(campaign.Run!);
        Assert.NotEqual(Ids(floors), Ids(new RunGenerator(Catalog, Balance).Generate(Catalog.ThemeOf(1)!, 5)));

        var loot = floors[0].Contents.Loot[0].Item;
        Assert.Equal(SackResult.OK, campaign.Run!.Take(loot, SackArea.MAIN, new GridPoint(0, 0), 0));

        var loaded = file.Open().Run!;
        Assert.Equal(Ids(floors), Ids(Floors(loaded)));
        Assert.Contains(loot.InstanceId, loaded.Taken);
        Assert.Equal(1, Ids(floors).Count(id => id.StartsWith(loot.InstanceId + ":", StringComparison.Ordinal)));

        static IReadOnlyList<RunFloor> Floors(Run run) =>
            new RunGenerator(Catalog, Balance).Generate(Catalog.ThemeOf(run.Floor)!, run.Seed, run.StartHeat);

        static string[] Ids(IEnumerable<RunFloor> floors) =>
            [.. floors.SelectMany(floor => floor.Contents.Loot).Select(loot => $"{loot.Item.InstanceId}:{loot.Item.DefId}")];
    }

    [Fact]
    public void DamagedSave_FallsBackToTheBackup()
    {
        var campaign = Open();
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        var before = Text(campaign);
        campaign.Run!.MarkSpotted();

        var whole = File.ReadAllText(SavePath);
        File.WriteAllText(SavePath, whole[..(whole.Length / 2)]);
        Assert.Equal(before, Text(Open()));

        File.Delete(SavePath);
        Assert.Equal(before, Text(Open()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{"version":1}""")]
    [InlineData("""{"version":1,"campaign":{}}""")]
    [InlineData("""{"version":2,"campaign":{}}""")]
    [InlineData("""{"version":0,"campaign":{}}""")]
    [InlineData("""{"version":"1","campaign":{}}""")]
    [InlineData("[]")]
    public void UnreadableSave_IsReported_AndNeverOverwritten(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SavePath)!);
        File.WriteAllText(SavePath, text);
        Assert.Throws<SaveException>(Open);

        File.WriteAllText(SavePath + ".bak", text);
        Assert.Throws<SaveException>(Open);
        Assert.Equal(text, File.ReadAllText(SavePath));
    }

    [Fact]
    public void NewerSave_IsRefused_EvenWithABackup()
    {
        Open().StartRun(GoblinVariantId.SNEAK, 1, 5);
        File.Copy(SavePath, SavePath + ".bak");
        File.WriteAllText(SavePath, """{"version":3}""");

        Assert.Contains("newer version", Assert.Throws<SaveException>(Open).Message);
    }

    /// <summary>
    /// version-1.save was written by the game before goblins had to be earned, in the middle of a trip with the Hobgoblin.
    /// Never make it again with a newer game.
    /// </summary>
    [Fact]
    public void AVersion1Save_KeepsEverything_AndEveryGoblin()
    {
        var old = Path.Combine(RepoPaths.Root(), "tests", "LGS.Core.Tests", "version-1.save");
        Directory.CreateDirectory(Path.GetDirectoryName(SavePath)!);
        File.Copy(old, SavePath);

        var campaign = Open();
        Assert.Equal((85, 320, 2.67, 145), (campaign.GoldGP, campaign.Xp, campaign.Heat, campaign.Run!.Hp));
        Assert.Equal(["046", "006"], campaign.Stash.Select(item => item.DefId));
        Assert.Equal("002", Assert.Single(campaign.Run.Sack.Items).Def.Id);
        Assert.Equal(GoblinVariantId.HOBGOBLIN, campaign.Run.Goblin);
        Assert.Equal([GoblinVariantId.PRY_RAT, GoblinVariantId.HOBGOBLIN], campaign.Unlocked);

        // Converted on disk at once, with the old file kept as it was.
        var kept = Path.Combine(Path.GetDirectoryName(SavePath)!, "game-version-1.json");
        Assert.Contains("\"version\":2", File.ReadAllText(SavePath));
        Assert.Equal(File.ReadAllText(old), File.ReadAllText(kept));

        campaign.Leave(FloorExit.HOME, new TaxStatus());
        campaign.StartRun(GoblinVariantId.PRY_RAT, 1, 5);
        Assert.Equal(Text(campaign), Text(Open()));
        Assert.Equal(["game-version-1.json", "game.json", "game.json.bak"], Files());
    }

    [Fact]
    public void AVersion1Backup_IsConverted_WhenTheSaveIsDamaged()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SavePath)!);
        File.Copy(Path.Combine(RepoPaths.Root(), "tests", "LGS.Core.Tests", "version-1.save"), SavePath + ".bak");
        File.WriteAllText(SavePath, """{"version":1,"camp""");

        Assert.Equal(320, Open().Xp);
        Assert.Equal(320, Open().Xp);
        Assert.Contains("game-version-1.json", Files());
    }

    [Fact]
    public void StartingOver_KeepsTheOldGame_AndNeverOverwritesOne()
    {
        var file = new SaveFile(SavePath, Catalog, Balance);
        Assert.Null(file.StartOver().OldGame);

        var campaign = file.Open();
        campaign.StartRun(GoblinVariantId.SNEAK, 1, 5);
        campaign.GetCaught(new TaxStatus());
        var old = Text(campaign);

        var (fresh, name) = file.StartOver();
        Assert.Equal("game-old.json", name);
        Assert.Null(fresh.Run);
        Assert.Equal(Text(new Campaign(Catalog, Balance)), Text(Open()));
        fresh.StartRun(GoblinVariantId.HOARDER, 1, 6);
        Assert.Equal(GoblinVariantId.HOARDER, Open().Run!.Goblin);

        Assert.Equal("game-old-2.json", file.StartOver().OldGame);
        Assert.Equal(old, Text(new SaveFile(Path.Combine(Path.GetDirectoryName(SavePath)!, "game-old.json"), Catalog, Balance).Open()));
    }

    [Fact]
    public void StartingOver_AlsoKeepsTheBackup_BecauseTheSaveMayBeDamaged()
    {
        Open().StartRun(GoblinVariantId.SNEAK, 1, 5);
        Open().Run!.MarkSpotted();
        File.WriteAllText(SavePath, "{");
        var file = new SaveFile(SavePath, Catalog, Balance);
        Assert.NotNull(file.Open().Run);

        file.StartOver();
        Assert.Null(Open().Run);
        Assert.NotNull(new SaveFile(Path.Combine(Path.GetDirectoryName(SavePath)!, "game-old.json"), Catalog, Balance).Open().Run);
    }

    private IEnumerable<string?> Files() =>
        Directory.GetFiles(Path.GetDirectoryName(SavePath)!).Select(Path.GetFileName).Order(StringComparer.Ordinal);

    [Fact]
    public void GameCommand_CarriesOnBetweenCalls()
    {
        Assert.Equal(0, Play("start:SNEAK:1", "take:041x100@0,0", "take:pocket:046@0,0", "down").ExitCode);

        var (exitCode, output) = Play("home", "sell");
        Assert.Equal(0, exitCode);
        Assert.Contains("WENT_HOME: kept 1 items, lost 0, +85 GP in coins, +1.87 Heat", output);
        Assert.Contains("Sold for 102 GP after 15% tax", output);
        Assert.EndsWith(
            "Purse 187 GP, stash 0 items, Heat 1.87 of 100, themes unlocked 1 of 4\nThe goblin is at home.\n", output);

        Assert.Equal(1, Play("home").ExitCode);
        Assert.Equal(1, Play("start:SNEAK:1", "take:003@0,0", "take:001@1,1").ExitCode);
        Assert.Contains("1 items in the sack", Play().Output);
        Assert.Contains("CAUGHT: kept 0 items, lost 1", Play("spotted", "hurt:1", "caught").Output);

        Assert.Contains("  stash2  #002\n", Play("start:SNEAK:1", "take:002@0,0", "home").Output);
        Assert.Contains("1 items in the sack", Play("start:SNEAK:1:stash2@1,0").Output);
    }

    [Theory]
    [InlineData("dance")]
    [InlineData("start:DRAGON:1")]
    [InlineData("start:99:1")]
    [InlineData("start:SNEAK:2")]
    [InlineData("start:PRY_RAT:1")]
    [InlineData("start:SNEAK:x")]
    [InlineData("start:SNEAK:1:stash1")]
    [InlineData("start:SNEAK:1:stash1@0,0")]
    public void GameCommand_ExplainsBadInput(string step)
    {
        var (exitCode, output) = Play(step);

        Assert.Equal(2, exitCode);
        Assert.Contains("Usage:", output);
        Assert.Equal(2, GameCommand.Run([], DataRoot, new StringWriter()));
    }
}
