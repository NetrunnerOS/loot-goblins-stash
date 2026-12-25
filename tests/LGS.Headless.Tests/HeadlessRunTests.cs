using System.Text.Json;
using LGS.Core.Data;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.Save;

namespace LGS.Headless.Tests;

public sealed class HeadlessRunTests
{
    [Fact]
    public void AFullFifteenMinuteRun_IsPlayedToTheEnd()
    {
        var run = Samples.Play(new RunSetup(GoblinVariantId.SNEAK, 1, 1), staySeconds: 270);

        Assert.Equal(RunEnd.FINISHED, run.Result!.End);
        Assert.InRange(run.Ticks * HeadlessRun.TickSeconds / 60, 13.5, 17);
        Assert.Equal(1, run.Campaign.FinishedThemes);
        Assert.Equal((run.Ticks / HeadlessRun.TicksPerFingerprint) + 1, run.Fingerprints.Count);
        Assert.Throws<InvalidOperationException>(() => run.Do(Go.Wait(1)));
    }

    [Fact]
    public void SavingAtAnyMoment_LosesNothing()
    {
        var folder = Directory.CreateTempSubdirectory("lgs-headless");
        try
        {
            var replay = Samples.Play(new RunSetup(GoblinVariantId.SNEAK, 2, 7), maxLoad: 1.6).ToReplay();
            var run = new HeadlessRun(Samples.Catalog, Samples.Balance, new Campaign(replay.Start, Samples.Catalog, Samples.Balance));
            var file = new SaveFile(Path.Combine(folder.FullName, "my.save"), Samples.Catalog, Samples.Balance);
            var saves = 0;
            foreach (var (action, i) in replay.Actions.Select((action, i) => (action, i)))
            {
                run.Do(action);
                if (i % 40 != 0 && run.Result is null)
                {
                    continue;
                }

                file.Save(run.Campaign);
                var loaded = file.Load();
                Assert.Equal(Json(run.Campaign.ToState()), Json(loaded.ToState()));
                saves++;
                if (loaded.Run?.FloorNow is { } floor)
                {
                    // The heroes carry on from exactly where the save left them.
                    var play = new FloorPlay(loaded, run.Floor, Samples.Catalog, Samples.Balance, new TaxStatus());
                    Assert.Equal(Json(floor.Squads), Json(play.Squads.Select(squad => squad.Snapshot())));
                    Assert.Equal(floor.Seconds, play.Seconds);
                }
            }

            Assert.True(saves > 10);
        }
        finally
        {
            folder.Delete(recursive: true);
        }

        static string Json<T>(T value) => JsonSerializer.Serialize(value, LgsJson.Options);
    }

    [Fact]
    public void ARefusedAction_ReturnsFalse()
    {
        var run = new HeadlessRun(Samples.Catalog, Samples.Balance, new RunSetup(GoblinVariantId.SNEAK, 1, 1)).Enter();

        Assert.False(run.Do(new Leave(FloorExit.DOWN)));
        Assert.False(run.Do(new PickUp("nothing", SackArea.MAIN, 0, 0, 0)));
        Assert.False(run.Do(new MendSack()));
        Assert.False(run.Do(new CallDumbwaiter()));
        Assert.Throws<ArgumentOutOfRangeException>(() => run.Do(Go.Wait(0)));
    }
}
