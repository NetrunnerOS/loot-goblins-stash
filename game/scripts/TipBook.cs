using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.Headless;
using LGS.HeroAI;

namespace LGS.Game;

/// <summary>Something the game explains once, in a small window, the first time it comes up.</summary>
/// <param name="Id">Remembered once it is read. With a new id, everyone sees the tip again.</param>
/// <param name="Text">One or two short sentences. *Stars* around a key make it stand out.</param>
/// <param name="Picture">The key of a picture, or null.</param>
public sealed record Tip(string Id, string Title, string Text, string? Picture = null);

/// <summary>What is going on in a run, for deciding which tip fits.</summary>
/// <param name="Calm">Nobody hunts the goblin, it is not busy, and the last tip is a while ago.</param>
/// <param name="KeyOf">The number key that a kind of item is on, or null.</param>
public sealed record Moment(HeadlessRun Run, GoblinSight Sight, bool SackOpen, bool Calm, Func<string, int?> KeyOf)
{
    public Run Trip => Run.Campaign.Run!;

    public GoblinOnFloor Goblin => Run.Play.Goblin;

    public Sack Sack => Trip.Sack;

    /// <summary>Heroes on their feet that the player can see.</summary>
    public IEnumerable<Hero> Heroes => Run.Play.Squads.SelectMany(squad => squad.Heroes)
        .Where(hero => !hero.Gone && !hero.Fallen && Sight.CanSee(hero.Position));

    public bool Near(WorldPoint spot, double metres) => Goblin.Position.DistanceTo(spot) <= metres && Sight.CanSee(spot);
}

/// <summary>
/// Every tip, and when it fits. To add one, add a line to a list. Items and perks need no line: their tips come from
/// <see cref="ItemText"/> and <see cref="PerkText"/>.
/// </summary>
public sealed class TipBook
{
    private readonly GameData _data;
    private readonly PerkText _perks;
    private readonly (Tip Tip, Func<Campaign, bool> When)[] _atHome;
    private readonly (Tip Tip, Func<Moment, bool> When)[] _atOnce;
    private readonly (Tip Tip, Func<Moment, bool> When)[] _whenCalm;

    public TipBook(GameData data)
    {
        _data = data;
        _perks = new PerkText(data.Catalog, data.Tuning);
        var tears = new SeamTearRules(data.Tuning);
        var talkM = N("monsters.talkM");
        _atHome =
        [
            (new("home", "Your stash", "Pick a goblin and a place, then start the run.\nLoot you bring home lands here. Sell it, or pack it for the next run."),
                campaign => campaign.Run is null),
            (new("rewards", "Back home", $"*XP* buys perks. You earn more by coming home overloaded, or by never being hunted.\n*Heat* goes up with what you steal. From {N("heat.boost.firstAt")}, heroes are tougher and vaults are richer."),
                campaign => campaign.Xp > 0 || campaign.Heat > 0),
        ];
        _atOnce =
        [
            (new("start", "Fill your sack and get out", "*W A S D* move     *Shift* sprint     *Ctrl* sneak\n*E* use or pick up     *Tab* sack     *F1* all keys"),
                _ => true),
            (new("hunted", "They're after you!", "Get out of sight and stay quiet for a few seconds, and they lose you. Heroes can't follow you into tunnels.\nAt 0 health you are caught, and lose your sack.", "fx.marker.hunting"),
                now => now.Run.Play.Squads.Any(squad => squad.IsHunting)),
            (new("sack", "Your sack", "Drag to move, *R* turns, drag it out to drop it.\nThe secret pocket is safe, even if you are caught.\nThe game goes on while the sack is open."),
                now => now.SackOpen),
            (new("potion-slots", "Potion slots", "Potions and flasks make no noise in here."),
                now => now.SackOpen && now.Sack.GridOf(SackArea.POTION_SLOTS).Cells > 0),
            (new("poison", "Poisoned", "It hurts every second until it wears off. Antivenom Moss cures it.", "item.icon.091"),
                now => now.Trip.PoisonSeconds > 0),
            (new("overtime", "Overtime", "A second, stronger squad is searching every room. When this clock runs out too, every hero knows where you are."),
                now => now.Run.Play.Overtime),
        ];
        _whenCalm =
        [
            (new("hurt", "You're hurt", "At 0 health you are caught, and keep only what is in the secret pocket. Potions and food heal you."),
                now => now.Trip.Hp * 2 <= data.Catalog.GoblinVariants[now.Trip.Goblin].HpMax),
            (new("heroes", "Heroes", "*?* They are looking for you.   *!* They are after you.\nThe ring around you is how far they can hear you. Sneaking makes it smaller.", "fx.marker.suspicious"),
                now => now.Heroes.Any()),
            (new("strain", "The sack can tear", "Every step like this can tear it, and then loot falls out. Drop something. A Sinew-and-Needle Kit or Barnaby mends it."),
                now => tears.IsAtRisk(now.Goblin.Load.Ratio, now.Trip.Perks.TearThresholdL)),
            (new("heavy", "Over your safe load", "You are slower and louder now. But coming home like this earns extra XP."),
                now => now.Goblin.Load.Ratio > 1),
            (new("barnaby", "Barnaby", "He buys cursed things for credit, which only he takes. He also sells supplies and mends your sack."),
                now => now.Run.Play.Shop is not null),
            (new("monsters", "Monsters", "Most leave you alone until you annoy them. Press *B* to bribe one. Each has its own price, and its own favour.", "fx.marker.bribed"),
                now => now.Run.Play.Monsters.Any(monster => FloorPlay.DealsWith(monster).Count > 0 && now.Near(monster.Position, talkM))),
            (new("passage", "A hidden passage", "Heroes never go in here. You can smash a cracked wall, but it is loud. A bolted door takes a Pry-Bar or acid."),
                now => now.Goblin.PassageSpotted),
            (new("dumbwaiter", "The dumbwaiter", "It takes you and your loot home. Call it, and it comes after a few seconds. Heroes hear its bell."),
                now => now.Near(WorldPoint.MiddleOf(now.Run.Floor.Population.WayHome.Tile), CloseM)),
            (new("stairs", "Stairs down", "There is more loot below, but no way back up. With a full sack, take the dumbwaiter home."),
                now => now.Run.Floor.Population.WayDown is { } stairs && now.Near(WorldPoint.MiddleOf(stairs.Tile), CloseM)),
            (new("shiv", "Your shiv", "*Space* stabs. It hurts most when they don't suspect you, but then they hunt you."),
                now => now.Trip.Goblin != GoblinVariantId.HOBGOBLIN && now.Heroes.Any(hero => now.Near(hero.Position, N("shiv.reachM")))),
            (new("bodies", "Loot on a body", "Armour takes longer to pull off. Stand still until it is done."),
                now => now.Goblin.LootInReach.Any(loot => now.Goblin.SecondsToTake(loot) > N("loot.pickUpSeconds"))),
            (new("keys", "Keys 1 to 5", "Point at anything you can use in the sack and press a number to put it on that key."),
                now => now.SackOpen && now.Sack.Items.Any(item => Belt.Fits(item.Def.Id))),
            (new("curses", "Cursed!", "Point at it in the sack to see what it does. Barnaby pays well for cursed things.", "fx.marker.cursed"),
                now => now.Sack.Items.Any(item => data.IsCursed(item.Instance))),
            (new("clinking", "Clinking metal", "Metal touching metal is loud. Cloth beside it helps."),
                now => now.SackOpen && now.Sack.Items.Count(item => item.Def.Clink >= N("noise.hardClinkMin")) > 1),
            (new("sharp", "Sharp things", "They make the sack tear sooner. Keep them away from its edge."),
                now => now.SackOpen && now.Sack.Items.Any(item => item.Def.SharpBorderPenalty is > 0)),
            (new("bonus", "A hidden bonus", "This is worth more than it looks. Barnaby can reveal the bonus."),
                now => now.SackOpen && now.Sack.Items.Any(item => ItemText.HidesBonus(item.Instance))),
        ];
    }

    /// <summary>How close to an exit its tip shows.</summary>
    private const double CloseM = 6;

    /// <summary>The next tip on the home screen, or null.</summary>
    public Tip? AtHome(Campaign campaign) => First(_atHome, campaign);

    /// <summary>The tip for the perk screen, or null once it is read.</summary>
    public Tip? AtPerks() => New(new Tip(
        "perks", "Perks", $"All your goblins share the XP, and a perk is yours for good. Each goblin wears up to {PerkLoadoutValidator.MaxEquippedSlots}.\nPoint at a perk for the details."));

    /// <summary>The tip that fits what is going on in the run, or null.</summary>
    public Tip? InRun(Moment now) =>
        First(_atOnce, now) ?? (now.Calm ? First(_whenCalm, now) ?? ForPerk(now) ?? ForItem(now) : null);

    private Tip? First<T>((Tip Tip, Func<T, bool> When)[] tips, T now) =>
        tips.FirstOrDefault(entry => _data.Tips.IsNew(entry.Tip.Id) && entry.When(now)).Tip;

    private Tip? New(Tip tip) => _data.Tips.IsNew(tip.Id) ? tip : null;

    /// <summary>An ability, the first time the goblin could use it.</summary>
    private Tip? ForPerk(Moment now)
    {
        var tricks = now.Run.Play.Tricks;
        var ready = new (int Perk, bool Now)[]
        {
            (PerkIds.VelvetFingers, tricks.StealTarget is not null),
            (PerkIds.SnuffDart, tricks.LightTarget is not null),
            (PerkIds.PlayPossum, now.Heroes.Any()),
            (PerkIds.VolatileRecycling, now.Sack.Items.Any(item => tricks.CanCrush(item.Instance.InstanceId))),
            (PerkIds.ShoulderCharge, now.Goblin.Load.Ratio >= N("perk.charge.minL") && now.Goblin.Load.CanSprint),
        };
        return ready
            .Where(ability => ability.Now && now.Trip.Perks.Has(ability.Perk))
            .Select(ability => _data.Catalog.Perks[ability.Perk])
            .Select(perk => New(new Tip($"perk-{perk.Id}", perk.Name, _perks.Of(perk))))
            .FirstOrDefault(tip => tip is not null);
    }

    /// <summary>An item that does something, the first time it is in the sack.</summary>
    private Tip? ForItem(Moment now)
    {
        foreach (var def in now.Sack.Items.Select(item => item.Def))
        {
            var id = $"item-{def.Id}";
            if (_data.Tips.IsNew(id) && _data.Items.Use(def.Id) is { } use)
            {
                return new Tip(id, def.Name, $"{use.Details ?? $"{use.Does}."}{HowTo(def.Id, now.KeyOf(def.Id))}", $"item.icon.{def.Id}");
            }
        }

        return null;
    }

    private static string HowTo(string id, int? key)
    {
        if (Supplies.IsPutOn(id) && !Supplies.IsThrown(id))
        {
            return "\nOpen the sack and drag it onto the item.";
        }

        if (!Belt.Fits(id))
        {
            return "";
        }

        var press = key is { } number ? $"Press *{number + 1}*" : "Put it on a number key in the sack, and press that";
        return FoodRules.IsFood(id) ? $"\n{press} and stand still for a moment."
            : id == SupplyIds.PianoWire ? $"\n{press} to lay it at your feet."
            : id == TreasureIds.RoyalWrit ? $"\n{press} or drag it out of the sack."
            : Supplies.IsThrown(id) ? $"\n{press} to throw it at the mouse."
            : $"\n{press} to use it.";
    }

    private double N(string key) => _data.Tuning.Value(key);
}
