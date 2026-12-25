using Godot;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Goblins;
using LGS.Headless;

namespace LGS.Game;

/// <summary>Bribes for the nearest monster in talking distance, Barnaby's shop, or the basket for the dumbwaiter.</summary>
public partial class DealPanel : PanelContainer
{
    private const float MostHeight = 420;

    private readonly GameData _data = null!;
    private readonly HeadlessRun _run = null!;
    private readonly Func<PlayerAction, bool> _do = null!;
    private readonly Action<string> _say = null!;
    private readonly VBoxContainer _list = new() { CustomMinimumSize = new Vector2(380, 0) };
    private readonly HashSet<string> _chosen = [];
    private readonly int _ferryCells;
    private bool _basket;
    private readonly int _healthPrice;
    private readonly double _talkM;
    private string _shown = "";

    public DealPanel()
    {
    }

    public DealPanel(GameData data, HeadlessRun run, Func<PlayerAction, bool> act, Action<string> say)
    {
        _data = data;
        _run = run;
        _do = act;
        _say = say;
        _ferryCells = (int)data.Tuning.Value("monsters.ferry.cells");
        _healthPrice = (int)data.Tuning.Value("monsters.bribe.health");
        _talkM = data.Tuning.Value("monsters.talkM");
        AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(400, 0), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        scroll.AddChild(_list);

        // As high as what is on it, up to a point.
        _list.MinimumSizeChanged += () =>
        {
            scroll.CustomMinimumSize = new Vector2(400, Math.Min(_list.GetCombinedMinimumSize().Y, MostHeight));
            ResetSize();
        };
        AddChild(Look.Box(scroll));
        SetAnchorsPreset(LayoutPreset.CenterLeft);
        OffsetLeft = 20;
        OffsetTop = -190;
        VisibilityChanged += () =>
        {
            _chosen.Clear();
            _shown = "";
            Refresh();
        };
    }

    public bool HasSomeone => _run.Play.Shop is not null || NearestDealer() is not null;

    /// <summary>The monster in talking distance, or null. Barnaby comes first, but he is not one.</summary>
    public string? Monster => _run.Play.Shop is null && NearestDealer() is { } index
        ? _run.Play.Monsters[index].Def.DisplayName
        : null;

    private Run Run => _run.Campaign.Run!;

    /// <param name="basket">True to pack a basket for the dumbwaiter instead of talking to anyone.</param>
    public void Open(bool basket = false)
    {
        _basket = basket;
        _shown = "";
        Visible = true;
        Refresh();
    }

    /// <summary>Call this after every step. Buttons are only made anew when an offer changed, or clicks would get lost.</summary>
    public void Refresh()
    {
        if (!Visible || _run.Campaign.Run is null)
        {
            return;
        }

        var shop = _basket ? null : _run.Play.Shop;
        var dealer = _basket ? null : NearestDealer();
        if (_basket ? !_run.Play.Goblin.CanSendBasket : shop is null && dealer is null)
        {
            Visible = false;
            return;
        }

        _chosen.IntersectWith(Run.Sack.Items.Select(item => item.Instance.InstanceId));
        var sack = string.Join(',', Run.Sack.Items.Select(item => $"{item.Instance.InstanceId}{item.Instance}"));
        var state = $"{shop is not null}|{dealer}|{(dealer is { } index ? _run.Play.Monsters[index].Mood : null)}|{sack}|{string.Join(',', _chosen)}|{_run.Campaign.GoldGP}|" +
            $"{_run.Campaign.BarnabyCredit}|{Run.Hp}|{Run.SackDurability}|{shop?.Stock.Count}";
        if (state == _shown)
        {
            return;
        }

        _shown = state;
        Look.Clear(_list);
        if (_basket)
        {
            ShowBasket();
        }
        else if (shop is not null)
        {
            ShowShop(shop);
        }
        else
        {
            ShowDeals(dealer!.Value);
        }
    }

    private static string Offer(MonsterDeal deal) => deal switch
    {
        MonsterDeal.GUARD => "Hold up heroes in this room",
        MonsterDeal.IGNORE => "Leave you alone on this floor",
        MonsterDeal.ATTACK_HEROES => "Go and fight the heroes",
        MonsterDeal.TRAP => "Set a trap where you stand",
        MonsterDeal.IMPROVE => "Improve one item:",
        MonsterDeal.SILK_WRAP => "Give you a silk wrap",
        MonsterDeal.FERRY => "Take loot home for you:",
        MonsterDeal.GEM => "Give you a rare gem",
        _ => "Lift one curse:",
    };

    private static string Why(BribeResult result) => result switch
    {
        BribeResult.TOO_FAR => "Too far away.",
        BribeResult.NO_DEAL => "No more deals here.",
        BribeResult.NOT_ACCEPTED => "They don't want that.",
        BribeResult.CANNOT_AFFORD => "You can't afford that.",
        _ => "Choose an item first.",
    };

    private int? NearestDealer()
    {
        var goblin = _run.Play.Goblin;
        return Enumerable.Range(0, _run.Play.Monsters.Count)
            .Where(index =>
            {
                var monster = _run.Play.Monsters[index];
                return (FloorPlay.DealsWith(monster).Count > 0 || OffersOf(monster).Any()) &&
                    goblin.Position.DistanceTo(monster.Position) <= _talkM &&
                    goblin.Map.CanSee(goblin.Position, monster.Position.Tile);
            })
            .OrderBy(index => goblin.Position.DistanceTo(_run.Play.Monsters[index].Position))
            .Select(index => (int?)index)
            .FirstOrDefault();
    }

    /// <summary>What this monster would buy, which is not its deal for the floor.</summary>
    private IEnumerable<(ItemInstance Item, int Gold)> OffersOf(Monster monster) => Run.Sack.Items
        .Select(item => (item.Instance, Gold: _run.Play.OfferFor(monster, item.Instance.InstanceId)))
        .Where(offer => offer.Gold is not null)
        .Select(offer => (offer.Instance, offer.Gold!.Value));

    private void ShowDeals(int index)
    {
        var monster = _run.Play.Monsters[index];
        Title(monster.Def.DisplayName);
        foreach (var (item, gold) in OffersOf(monster))
        {
            _list.AddChild(Look.Button($"Sell {_data.Name(item)}: +{gold} gold", () => _do(new SellTo(index, item.InstanceId))));
        }

        foreach (var deal in FloorPlay.DealsWith(monster))
        {
            _list.AddChild(new HSeparator());
            Line(Offer(deal));
            var needsItems = deal is MonsterDeal.IMPROVE or MonsterDeal.LIFT_CURSE or MonsterDeal.FERRY;
            if (needsItems)
            {
                ShowChoices(deal);
            }

            var ready = !needsItems || _chosen.Count > 0;
            var free = Run.Perks.Has(TrickId.OLD_FRIENDS);
            if (free)
            {
                Pay("Free, for an old friend", BribeKind.FREE, null);
            }

            var wants = FloorPlay.Accepts(monster, deal);
            foreach (var item in Run.Sack.Items.Where(item => wants.Contains(item.Def.Id) && !item.Placement.Locked && !_chosen.Contains(item.Instance.InstanceId)))
            {
                if (!free)
                {
                    Pay($"Give {item.Def.Name}", BribeKind.ITEM, item.Instance.InstanceId);
                }

                if (deal == MonsterDeal.GUARD && item.Def.Id == SupplyIds.BoarRibs && Run.Perks.Has(PerkIds.BribeStew) &&
                    Run.Sack.Items.FirstOrDefault(other => other.Def.Id == SupplyIds.CaveShroom && !other.Placement.Locked) is { } shroom)
                {
                    _list.AddChild(Look.Button(
                        $"Give {item.Def.Name} and {shroom.Def.Name}, for {monster.Def.Bribe.GuardSecondsBoosted:0} s",
                        () => Strike(index, deal, BribeKind.ITEM, item.Instance.InstanceId, [shroom.Instance.InstanceId])));
                }
            }

            if (free)
            {
                continue;
            }

            if (deal == MonsterDeal.ATTACK_HEROES && monster.Def.Id == DenizenId.SKELETON_CREW && _run.Play.WandReady)
            {
                Pay($"Wave the {_data.Catalog.Items[TreasureIds.RibWand].Name}", BribeKind.WAND, null);
            }

            if (FloorPlay.TakesGold(monster, deal))
            {
                Pay($"Pay {_run.Play.BribeGold} gold", BribeKind.GOLD, null, _run.Campaign.GoldGP >= _run.Play.BribeGold);
            }

            if (monster.Def.Bribe.AltCurrency == BribeCurrency.LEECHES)
            {
                Pay($"Give {_healthPrice} health to the leeches", BribeKind.HEALTH, null, Run.Hp > _healthPrice);
            }

            Line($"Wants: {string.Join(", ", wants.Select(id => _data.Catalog.Items[id].Name))}", 12, Look.Bone);

            void Pay(string text, BribeKind kind, string? item, bool affordable = true) =>
                _list.AddChild(Look.Button(text, () => Strike(index, deal, kind, item, needsItems ? [.. _chosen] : null), ready && affordable));
        }
    }

    /// <summary>What goes home by the dumbwaiter while the goblin stays.</summary>
    private void ShowBasket()
    {
        Title("Send loot home");
        Line("It stays yours, even if you are caught. Heroes hear the bell.");
        ShowChoices(null);
        _list.AddChild(new HSeparator());
        _list.AddChild(Look.Button("Send it up", () =>
        {
            if (_do(new SendBasket([.. _chosen])))
            {
                _say("Up it goes. The bell rings!");
            }
        }, _chosen.Count > 0));
    }

    /// <param name="deal">Null for the basket.</param>
    private void ShowChoices(MonsterDeal? deal)
    {
        var useful = Run.Sack.Items.Where(item => deal switch
        {
            MonsterDeal.IMPROVE => Run.CanImprove(item),
            MonsterDeal.LIFT_CURSE => _data.IsCursed(item.Instance),
            _ => !item.Placement.Locked,
        }).ToArray();
        if (useful.Length == 0)
        {
            Line("You have nothing for this.", 13, Look.Bone);
        }

        if (CellsFor(deal) is { } cells)
        {
            Line($"{ChosenCells()} of {cells} squares", 13, Look.Bone);
        }

        foreach (var item in useful)
        {
            var id = item.Instance.InstanceId;
            _list.AddChild(Look.Button(_data.Name(item.Instance), () => Choose(deal, item), chosen: _chosen.Contains(id)));
        }
    }

    private int ChosenCells() => Run.Sack.Items
        .Where(item => _chosen.Contains(item.Instance.InstanceId)).Sum(item => item.Def.Footprint.Cells);

    /// <summary>How many squares of loot can go home, or null for a deal about one item.</summary>
    private int? CellsFor(MonsterDeal? deal) => deal switch
    {
        null => Run.Perks.BasketCells,
        MonsterDeal.FERRY => _ferryCells,
        _ => null,
    };

    private void Choose(MonsterDeal? deal, SackItem item)
    {
        var id = item.Instance.InstanceId;
        if (!_chosen.Remove(id))
        {
            if (CellsFor(deal) is not { } cells)
            {
                _chosen.Clear();
            }
            else if (ChosenCells() + item.Def.Footprint.Cells > cells)
            {
                _say(deal is null ? "Too much for the basket." : "Too much for Murk.");
                return;
            }

            _chosen.Add(id);
        }

        Refresh();
    }

    private void Strike(int index, MonsterDeal deal, BribeKind kind, string? item, string[]? forItems)
    {
        var monster = _run.Play.Monsters[index];
        if (_do(new Bribe(index, deal, kind, item, forItems)))
        {
            _say($"{monster.Def.DisplayName}: deal.");
            _chosen.Clear();
        }
        else
        {
            _say(FloorPlay.DealsWith(monster).Contains(deal) ? Why(BribeResult.TOO_FAR) : Why(BribeResult.NO_DEAL));
        }
    }

    private void ShowShop(BarnabyShop shop)
    {
        Title("Barnaby");
        Line($"{_run.Campaign.BarnabyCredit} credit, {_run.Campaign.GoldGP} gold");
        var funds = (long)_run.Campaign.BarnabyCredit + _run.Campaign.GoldGP;
        _list.AddChild(new HSeparator());
        foreach (var offer in shop.Stock)
        {
            var button = Look.Button($"{offer.Def.Name}: {offer.PriceGP}", () => Buy(offer), funds >= offer.PriceGP);
            if (_data.Items.Use(offer.Def.Id) is { } use)
            {
                Look.Hint(button, use.Details ?? use.Does);
            }

            _list.AddChild(button);
        }

        var services = new List<Button>();
        foreach (var item in Run.Sack.Items)
        {
            if (shop.CreditFor(item.Instance.InstanceId) is { } credit)
            {
                services.Add(Look.Button($"Sell {_data.Name(item.Instance)}: +{credit} credit", () => _do(new SellCursed(item.Instance.InstanceId))));
            }
        }

        if (Run.Sack.Items.FirstOrDefault(item => item.Def.Id == SupplyIds.TongueJerky) is { } jerky)
        {
            services.Add(Look.Button($"Give him {jerky.Def.Name}: new things to buy", () =>
            {
                if (_do(new GiveJerky(jerky.Instance.InstanceId)))
                {
                    _say("Barnaby grins and unpacks new things.");
                }
            }));
        }

        if (shop.MendPriceGP > 0)
        {
            services.Add(Look.Button($"Mend the sack: {shop.MendPriceGP}", () => _do(new MendAtBarnaby()), funds >= shop.MendPriceGP));
        }

        foreach (var item in Run.Sack.Items.Where(item => ItemText.HidesBonus(item.Instance)))
        {
            services.Add(Look.Button(
                $"Reveal {_data.Name(item.Instance)}: {shop.AppraisePriceGP}",
                () => _do(new Appraise(item.Instance.InstanceId)),
                funds >= shop.AppraisePriceGP));
        }

        if (services.Count > 0)
        {
            _list.AddChild(new HSeparator());
        }

        foreach (var service in services)
        {
            _list.AddChild(service);
        }
    }

    private void Buy(ShopItem offer)
    {
        if (Run.Sack.FindPlace(new ItemInstance("offer", offer.Def.Id)) is not { } place)
        {
            _say("No room.");
            return;
        }

        _do(new Buy(offer.Slot, place.Area, place.Origin.X, place.Origin.Y, place.Rotation));
    }

    private void Title(string text) => _list.AddChild(Look.Text(text, 20, Look.Amber));

    private void Line(string text, int size = 14, Color? color = null)
    {
        var line = Look.Text(text, size, color);
        line.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _list.AddChild(line);
    }
}
