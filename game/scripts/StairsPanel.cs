using Godot;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Headless;

namespace LGS.Game;

/// <summary>
/// What the goblin chooses at the top of the stairs: a trick, and from the second trip on the way down. There is one card
/// for each thing on offer. A click or the number of a card picks it.
/// </summary>
public partial class StairsPanel : CenterContainer
{
    private const float CardWidth = 232;
    private const float CardHeight = 268;
    private const float PictureSize = 128;
    private const float WayWidth = 344;
    private const float WayHeight = 300;
    private const float HeadsWidth = 300;
    private const float HeadSize = 48;
    private const float RowPicture = 56;

    private readonly GameData _data = null!;
    private readonly HeadlessRun _run = null!;
    private readonly Action<PlayerAction> _act = null!;
    private readonly TrickText _tricks = null!;
    private readonly WayText _ways = null!;
    private readonly TipBook _book = null!;
    private readonly List<PlayerAction> _choices = [];
    private HashSet<TrickId> _known = [];
    private TipWindow? _tip;

    public StairsPanel()
    {
    }

    /// <param name="act">Does what the player chose, and calls <see cref="Refresh"/>.</param>
    public StairsPanel(GameData data, HeadlessRun run, Action<PlayerAction> act)
    {
        _data = data;
        _run = run;
        _act = act;
        _tricks = new TrickText(data.Catalog, data.Tuning);
        _ways = new WayText(data.Tuning);
        _book = new TipBook(data);
        _known = [.. run.Campaign.Earned];
    }

    public override void _Ready()
    {
        Theme = _data.Skin.Theme;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Refresh();
    }

    /// <summary>Shows what there is to choose now, or nothing.</summary>
    public void Refresh()
    {
        Look.Clear(this);
        _choices.Clear();
        Visible = _run.Choosing;
        if (!Visible)
        {
            _known = [.. _run.Campaign.Earned];
            return;
        }

        var trip = _run.Trip!;
        var page = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        page.AddThemeConstantOverride("separation", 16);
        AddChild(page);
        page.AddChild(Middle(Look.Text($"Floor {trip.Floor}", 34, Look.Amber)));
        if (trip.FloorOfTrip > 1 && _ways.Paid(trip.Ways[trip.FloorOfTrip - 2]) is { Length: > 0 } paid)
        {
            page.AddChild(News(WayText.PictureOf(trip.Ways[trip.FloorOfTrip - 2].Prize!.Value), paid));
        }

        foreach (var trick in _run.Campaign.Earned.Where(trick => !_known.Contains(trick)))
        {
            page.AddChild(News(TrickText.PictureOf(trick), _tricks.Earned(trick)));
        }

        var tricks = _run.Campaign.TrickOffer;
        var isSpare = trip is { FloorOfTrip: > 1, PicksLeft: 1 } && trip.Ways[trip.FloorOfTrip - 2].Prize == PrizeId.SPARE_TRICK;
        var title = tricks.Count > 0 ? isSpare ? "Pick one more" : "Pick a trick"
            : trip.FloorOfTrip > 1 ? "Choose the way down" : "Choose the way in";
        page.AddChild(Middle(Look.Text(title, 20)));
        var cards = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        cards.AddThemeConstantOverride("separation", 18);
        page.AddChild(cards);
        foreach (var trick in tricks)
        {
            cards.AddChild(Card(trick));
        }

        foreach (var way in _run.Campaign.WayOffer)
        {
            cards.AddChild(Card(way));
        }

        page.AddChild(Held(trip.Perks.Tricks));
        ShowTip();
    }

    /// <returns>True when the key picked something.</returns>
    public bool Press(Key key)
    {
        if (_tip is not null || key < Key.Key1 || key >= Key.Key1 + _choices.Count)
        {
            return false;
        }

        _act(_choices[(int)(key - Key.Key1)]);
        return true;
    }

    private Button Card(TrickId trick)
    {
        var family = Look.Text(TrickText.FamilyOf(trick), 14, TrickRules.Of(trick).IsMaster ? Look.Gold : Look.Bone);
        var (card, list) = Card(new PickTrick(trick), new Vector2(CardWidth, CardHeight), family);
        Look.Hint(card, _tricks.Of(trick));
        list.AddChild(Middle(Look.Picture(_data, TrickText.PictureOf(trick), PictureSize)));
        list.AddChild(Middle(Look.Text(_tricks.Name(trick), 18, Look.Ivory)));
        var does = Look.Text(_tricks.Short(trick), 14);
        does.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        does.HorizontalAlignment = HorizontalAlignment.Center;
        list.AddChild(does);
        return card;
    }

    /// <summary>Who is down there, what is odd about the floor, and what it pays. Each part has a hint of its own.</summary>
    private Button Card(Way way)
    {
        var marks = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        marks.AddThemeConstantOverride("separation", 2);
        for (var i = 0; i < WayRules.MaxMarks; i++)
        {
            marks.AddChild(Look.Picture(_data, i < WayRules.Marks(way) ? "ui.mark.on" : "ui.mark.off", 24));
        }

        var (card, list) = Card(new TakeWay(way.Squad, way.Mood), new Vector2(WayWidth, WayHeight), marks);
        list.AddThemeConstantOverride("separation", 10);

        var squad = Part(new VBoxContainer(), _ways.Of(way.Squad));
        squad.AddThemeConstantOverride("separation", 2);
        var heads = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
        heads.AddThemeConstantOverride("separation", 4);
        string[] pictures = [.. WayText.HeadsOf(way.Squad)];
        foreach (var head in pictures)
        {
            heads.AddChild(Look.Picture(_data, head, Math.Min(HeadSize, (HeadsWidth / pictures.Length) - 4)));
        }

        squad.AddChild(heads);
        squad.AddChild(Middle(Look.Text(WayText.Name(way.Squad), 20, Look.Ivory)));
        squad.AddChild(Middle(Look.Text(_ways.Short(way.Squad), 14)));
        list.AddChild(squad);
        list.AddChild(Row(WayText.PictureOf(way.Mood), WayText.Name(way.Mood), _ways.Short(way.Mood), _ways.Of(way.Mood), Look.Ivory));
        list.AddChild(way.Prize is { } prize
            ? Row(WayText.PictureOf(prize), WayText.Name(prize), _ways.Prize(way), _ways.PrizeOf(way), Look.Gold)
            : Row(null, "No prize", "", _ways.PrizeOf(way), Look.Bone));
        return card;
    }

    /// <summary>A picture with a name and a line beside it.</summary>
    private HBoxContainer Row(string? picture, string name, string line, string hint, Color color)
    {
        var row = Part(new HBoxContainer { CustomMinimumSize = new Vector2(0, RowPicture) }, hint);
        row.AddThemeConstantOverride("separation", 12);
        row.AddChild(picture is null
            ? new Control { CustomMinimumSize = new Vector2(RowPicture, RowPicture), MouseFilter = MouseFilterEnum.Ignore }
            : Look.Picture(_data, picture, RowPicture));
        var words = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
        words.AddThemeConstantOverride("separation", 0);
        words.AddChild(Look.Text(name, 17, color));
        if (line.Length > 0)
        {
            words.AddChild(Look.Text(line, 14));
        }

        row.AddChild(words);
        return row;
    }

    /// <summary>Part of a card with a hint of its own. Clicks go through to the card.</summary>
    private static T Part<T>(T part, string hint)
        where T : Control
    {
        part.MouseFilter = MouseFilterEnum.Pass;
        Look.Hint(part, hint);
        return part;
    }

    /// <summary>An empty card with its number and something in the other corner, and the list that takes the rest.</summary>
    private (Button Card, VBoxContainer List) Card(PlayerAction action, Vector2 size, Control corner)
    {
        _choices.Add(action);
        var card = Look.Button("", () => _act(action));
        card.CustomMinimumSize = size;
        var list = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        list.AddThemeConstantOverride("separation", 4);
        card.AddChild(list);
        list.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.Minsize, 14);
        var top = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        var number = Look.Text($"{_choices.Count}", 16, Look.Amber);
        number.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        top.AddChild(number);
        top.AddChild(corner);
        list.AddChild(top);
        return (card, list);
    }

    /// <summary>What the floor above has paid, or a trick it has earned.</summary>
    private HBoxContainer News(string picture, string words)
    {
        var row = Middle(new HBoxContainer());
        row.AddThemeConstantOverride("separation", 10);
        row.AddChild(Look.Picture(_data, picture, 40));
        var text = Look.Text(words, 17, Look.Gold);
        text.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(text);
        return row;
    }

    /// <summary>The tricks the goblin has. Always as high as one row, so that the cards never jump.</summary>
    private HBoxContainer Held(IReadOnlyList<TrickId> tricks)
    {
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center, CustomMinimumSize = new Vector2(0, 64) };
        row.AddThemeConstantOverride("separation", 10);
        foreach (var trick in tricks)
        {
            var picture = Look.Picture(_data, TrickText.PictureOf(trick), 64);
            picture.MouseFilter = MouseFilterEnum.Stop;
            Look.Hint(picture, $"{_tricks.Name(trick)}. {_tricks.Of(trick)}");
            row.AddChild(picture);
        }

        return row;
    }

    private void ShowTip()
    {
        if (_tip is null && (_run.Campaign.TrickOffer.Count > 0 ? _book.AtStairs() : _book.AtWays()) is { } tip)
        {
            _tip = new TipWindow(_data, tip, low: false, () => _tip = null);
            AddChild(_tip);
        }
    }

    private static T Middle<T>(T control)
        where T : Control
    {
        control.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        return control;
    }
}
