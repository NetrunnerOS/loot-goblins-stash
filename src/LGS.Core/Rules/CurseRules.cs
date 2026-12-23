using LGS.Core.Model;

namespace LGS.Core.Rules;

public enum CurseHappening
{
    /// <summary>A sound that heroes nearby hear.</summary>
    NOISE,

    /// <summary>The goblin loses health.</summary>
    DAMAGE,

    /// <summary>The goblet ate gold from a coin pouch.</summary>
    MEAL,
}

/// <summary>Something a carried curse just did.</summary>
/// <param name="Item">The cursed item.</param>
/// <param name="Amount">Metres a noise carries, health lost, or gold eaten.</param>
public sealed record CurseEvent(ItemInstance Item, CurseHappening What, double Amount);

/// <summary>
/// What curses do while their item is in the sack or the secret pocket. Each effect keeps its own clock in the
/// item's <see cref="CurseState"/>. A clock stands still while the item is not carried.
/// </summary>
public static class CurseRules
{
    // Keeps many small steps from ending just short of a limit.
    private const double Tolerance = 1e-9;

    private const string WailHook = "curse:one-shot-wail";
    private const string ActionNoiseHook = "curse:noise-on-action";

    /// <summary>True until the curse is lifted for good, also while it sleeps. No recorded state means it was never lifted.</summary>
    public static bool IsCursed(ItemDef def, ItemInstance item) =>
        def.Curse is not null && (item.CurseState?.Active ?? true);

    /// <summary>True for a curse that does its work right now.</summary>
    public static bool IsActive(ItemDef def, ItemInstance item) =>
        IsCursed(def, item) && item.CurseState is not { AsleepSeconds: > 0 };

    public static T? Effect<T>(ItemDef def, ItemInstance item)
        where T : CurseEffect => IsActive(def, item) ? def.Curse!.Effects.OfType<T>().FirstOrDefault() : null;

    /// <summary>The effects of one kind that the goblin carries.</summary>
    public static IEnumerable<T> Carried<T>(Sack sack)
        where T : CurseEffect => sack.Items.Select(item => Effect<T>(item.Def, item.Instance)).OfType<T>();

    /// <summary>Weight with the whole stack and what a curse has added so far.</summary>
    public static double WeightKg(ItemDef def, ItemInstance item) =>
        def.WeightKg + ((item.StackUnits - 1) * (def.Stack?.WeightPerUnitKg ?? 0)) +
        (Effect<WeightGrowthCurseEffect>(def, item) is { } growth
            ? Math.Min(growth.MaxKg, Elapsed(def, item, growth) / 60 * growth.KgPerMinute)
            : 0);

    /// <summary>Time left to flip an item, or null when it needs no flipping.</summary>
    /// <param name="pace">From <see cref="GoblinPerks.CursePace"/>.</param>
    public static double? SecondsToFlip(ItemDef def, ItemInstance item, double pace = 1) =>
        Effect<RequireUiFlipCurseEffect>(def, item) is { } flip
            ? (Clock(def, item, flip) is { } clock ? clock.NextTickAt - clock.ElapsedSeconds : flip.EverySeconds) / pace
            : null;

    /// <summary>How far a sprint is heard at the least, or 0.</summary>
    public static double SprintNoiseM(Sack sack) => Carried<SpecialCurseEffect>(sack)
        .Where(effect => effect.Hook == ActionNoiseHook).Select(RadiusM).DefaultIfEmpty(0).Max();

    /// <summary>Lets curses in the sack that Holy Water put to sleep wake up again in time.</summary>
    internal static void Wake(Sack sack, double seconds)
    {
        foreach (var item in sack.Items.Where(item => item.Instance.CurseState is { AsleepSeconds: > 0 }).ToArray())
        {
            sack.Improve(item.Instance.InstanceId, old => old with
            {
                CurseState = old.CurseState! with
                {
                    AsleepSeconds = Math.Max(0, Math.Round(old.CurseState.AsleepSeconds - seconds, 6)),
                },
            });
        }
    }

    /// <summary>Moves the clocks of everything in the sack forward.</summary>
    internal static IReadOnlyList<CurseEvent> Step(Sack sack, double seconds)
    {
        var events = new List<CurseEvent>();
        foreach (var item in sack.Items.Where(item => IsActive(item.Def, item.Instance)).ToArray())
        {
            foreach (var effect in item.Def.Curse!.Effects)
            {
                // Read again each time, because the effect before may have changed the item.
                var now = sack.Items.First(other => other.Instance.InstanceId == item.Instance.InstanceId);
                Step(sack, now, effect, seconds, events);
            }
        }

        return events;
    }

    /// <summary>Starts the clock of an item that has to be flipped again.</summary>
    internal static ItemInstance Flipped(ItemDef def, ItemInstance item) =>
        Effect<RequireUiFlipCurseEffect>(def, item) is { } flip
            ? WithClock(def, item, flip, new CurseChannelState(0, flip.EverySeconds))
            : item;

    private static void Step(Sack sack, SackItem item, CurseEffect effect, double seconds, List<CurseEvent> events)
    {
        var id = item.Instance.InstanceId;
        switch (effect)
        {
            case WeightGrowthCurseEffect:
                var grown = new CurseChannelState(Elapsed(item.Def, item.Instance, effect) + seconds, 0);
                sack.Improve(id, old => WithClock(item.Def, old, effect, grown));
                break;
            case SpecialCurseEffect { Hook: WailHook } wail when Clock(item.Def, item.Instance, effect) is null:
                // The clock only shows that it has screamed.
                sack.Improve(id, old => WithClock(item.Def, old, effect, new CurseChannelState(0, 0)));
                events.Add(new CurseEvent(item.Instance, CurseHappening.NOISE, RadiusM(wail)));
                break;
            case NoisePulseCurseEffect pulse when Ticks(pulse.EverySeconds):
                events.Add(new CurseEvent(item.Instance, CurseHappening.NOISE, pulse.RadiusM));
                break;
            case HpDrainCurseEffect drain when Ticks(drain.EverySeconds):
                events.Add(new CurseEvent(item.Instance, CurseHappening.DAMAGE, drain.Damage));
                break;
            case RequireUiFlipCurseEffect flip when Ticks(flip.EverySeconds):
                events.Add(new CurseEvent(item.Instance, CurseHappening.DAMAGE, flip.FailDamage));
                break;
            case GoldDrainCurseEffect meal when Ticks(60):
                if (sack.TakeCoinsBeside(id, meal.GpPerMinute))
                {
                    sack.Improve(id, old => old with { BonusGP = old.BonusGP + meal.ResaleBonusPerMeal });
                    events.Add(new CurseEvent(item.Instance, CurseHappening.MEAL, meal.GpPerMinute));
                }

                break;
        }

        bool Ticks(double every)
        {
            var clock = Clock(item.Def, item.Instance, effect) ?? new CurseChannelState(0, every);
            var elapsed = clock.ElapsedSeconds + seconds;
            var due = elapsed >= clock.NextTickAt - Tolerance;
            var next = due ? new CurseChannelState(0, every) : clock with { ElapsedSeconds = elapsed };
            sack.Improve(id, old => WithClock(item.Def, old, effect, next));
            return due;
        }
    }

    private static double Elapsed(ItemDef def, ItemInstance item, CurseEffect effect) =>
        Clock(def, item, effect)?.ElapsedSeconds ?? 0;

    private static CurseChannelState? Clock(ItemDef def, ItemInstance item, CurseEffect effect) =>
        item.CurseState?.ForChannel(Channel(def, effect));

    private static ItemInstance WithClock(ItemDef def, ItemInstance item, CurseEffect effect, CurseChannelState clock) =>
        item with
        {
            CurseState = new CurseState(true, new(item.CurseState?.Channels ?? []) { [Channel(def, effect)] = clock }),
        };

    /// <summary>The effect's kind and its place in the item's list, such as "HP_DRAIN:0".</summary>
    private static string Channel(ItemDef def, CurseEffect effect)
    {
        var kind = effect switch
        {
            WeightGrowthCurseEffect => "WEIGHT_GROWTH",
            NoisePulseCurseEffect => "NOISE_PULSE",
            HpDrainCurseEffect => "HP_DRAIN",
            RequireUiFlipCurseEffect => "REQUIRE_UI_FLIP",
            GoldDrainCurseEffect => "GOLD_DRAIN",
            _ => "SPECIAL",
        };
        return $"{kind}:{def.Curse!.Effects.TakeWhile(other => !ReferenceEquals(other, effect)).Count()}";
    }

    private static double RadiusM(SpecialCurseEffect effect) =>
        effect.Params?.TryGetProperty("radiusM", out var radius) == true ? radius.GetDouble() : 0;
}
