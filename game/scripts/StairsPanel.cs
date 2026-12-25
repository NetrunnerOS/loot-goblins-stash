using Godot;
using LGS.Core.Model;
using LGS.Core.Rules;
using LGS.Headless;

namespace LGS.Game;

/// <summary>
/// What the goblin chooses at the top of the stairs: one card for each trick on offer. A click or the number of a card
/// picks it.
/// </summary>
public partial class StairsPanel : CenterContainer
{
    private const float CardWidth = 232;
    private const float CardHeight = 268;
    private const float PictureSize = 128;

    private readonly GameData _data = null!;
    private readonly HeadlessRun _run = null!;
    private readonly Action<PlayerAction> _act = null!;
    private readonly TrickText _tricks = null!;
    private readonly TipBook _book = null!;
    private readonly List<PlayerAction> _choices = [];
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
        _book = new TipBook(data);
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
            return;
        }

        var trip = _run.Trip!;
        var page = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        page.AddThemeConstantOverride("separation", 16);
        AddChild(page);
        page.AddChild(Middle(Look.Text($"Floor {trip.Floor}", 34, Look.Amber)));
        page.AddChild(Middle(Look.Text("Pick a trick", 20)));
        var cards = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        cards.AddThemeConstantOverride("separation", 18);
        page.AddChild(cards);
        foreach (var trick in _run.Campaign.TrickOffer)
        {
            cards.AddChild(Card(trick));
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
        _choices.Add(new PickTrick(trick));
        var (number, action) = (_choices.Count, _choices[^1]);
        var card = Look.Button("", () => _act(action));
        card.CustomMinimumSize = new Vector2(CardWidth, CardHeight);
        Look.Hint(card, _tricks.Of(trick));
        var list = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        list.AddThemeConstantOverride("separation", 4);
        card.AddChild(list);
        list.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.Minsize, 14);
        var top = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        top.AddChild(Look.Text($"{number}", 16, Look.Amber));
        var family = Look.Text(TrickText.FamilyOf(trick), 14, TrickRules.Of(trick).IsMaster ? Look.Gold : Look.Bone);
        family.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        family.HorizontalAlignment = HorizontalAlignment.Right;
        top.AddChild(family);
        list.AddChild(top);
        list.AddChild(Middle(Look.Picture(_data, TrickText.PictureOf(trick), PictureSize)));
        list.AddChild(Middle(Look.Text(_tricks.Name(trick), 18, Look.Ivory)));
        var does = Look.Text(_tricks.Short(trick), 14);
        does.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        does.HorizontalAlignment = HorizontalAlignment.Center;
        list.AddChild(does);
        return card;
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
        if (_tip is null && _book.AtStairs() is { } tip)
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
