using Godot;
using LGS.Core.Model;
using LGS.Core.Rules;

namespace LGS.Game;

/// <summary>All the tricks there are, a column for each family, and what is still missing for the ones to earn.</summary>
public partial class TrickBook : VBoxContainer
{
    private const float PictureSize = 64;
    private const float CellHeight = 80;
    private const float WordsWidth = 164;

    private static readonly Color Dimmed = new(1, 1, 1, 0.35f);

    private readonly GameData _data = null!;
    private readonly Campaign _campaign = null!;
    private readonly Action _close = null!;
    private readonly TrickText _text = null!;

    public TrickBook()
    {
    }

    public TrickBook(GameData data, Campaign campaign, Action close)
    {
        _data = data;
        _campaign = campaign;
        _close = close;
        _text = new TrickText(data.Catalog, data.Tuning);
    }

    public override void _Ready()
    {
        AddThemeConstantOverride("separation", 12);
        var title = new HBoxContainer();
        title.AddThemeConstantOverride("separation", 24);
        title.AddChild(Look.Button("< Back", _close));
        title.AddChild(Look.Text("Trick Book", 30, Look.Amber));
        title.AddChild(Look.Text($"{TrickRules.All.Count(trick => _campaign.IsOpen(trick.Id))} / {TrickRules.All.Count}", 20, Look.Gold));
        AddChild(title);
        var columns = new HBoxContainer { SizeFlagsVertical = SizeFlags.ExpandFill };
        columns.AddThemeConstantOverride("separation", 14);
        AddChild(columns);
        foreach (var family in TrickRules.All.GroupBy(trick => trick.Family))
        {
            var list = new VBoxContainer();
            list.AddThemeConstantOverride("separation", 8);
            list.AddChild(Look.Text(TrickText.FamilyOf(family.First().Id), 20, Look.Amber));
            foreach (var trick in family)
            {
                list.AddChild(Cell(trick));
            }

            var panel = Look.Box(list);
            panel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            columns.AddChild(panel);
        }
    }

    private HBoxContainer Cell(TrickDef trick)
    {
        var open = _campaign.IsOpen(trick.Id);
        var cell = new HBoxContainer { CustomMinimumSize = new Vector2(0, CellHeight), MouseFilter = MouseFilterEnum.Stop };
        cell.AddThemeConstantOverride("separation", 10);
        var picture = Look.Picture(_data, TrickText.PictureOf(trick.Id), PictureSize);
        picture.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        picture.Modulate = open ? Colors.White : Dimmed;
        cell.AddChild(picture);
        var words = new VBoxContainer { Alignment = AlignmentMode.Center, MouseFilter = MouseFilterEnum.Ignore };
        words.AddThemeConstantOverride("separation", 0);
        words.AddChild(Look.Text(_text.Name(trick.Id), 16, open ? Look.Ivory : Look.Steel));
        cell.AddChild(words);
        var hint = $"{_text.Name(trick.Id)}. {_text.Of(trick.Id)}";
        if (trick.IsMaster)
        {
            words.AddChild(Look.Text("Master", 13, Look.Gold));
            hint += $" Turns up once you hold {TrickRules.ForMaster} other tricks of this family.";
        }
        else if (!open)
        {
            var (done, goal) = (_campaign.FeatOf(trick.Id).Done, _campaign.FeatGoal(trick.Id));
            var feat = Look.Text(_text.Feat(trick.Id), 13, Look.Bone);
            feat.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            feat.CustomMinimumSize = new Vector2(WordsWidth, 0);
            words.AddChild(feat);
            words.AddChild(Look.Text($"{done:N0} / {goal:N0}", 13, Look.Gold));
            hint += $" {_text.HowToEarn(trick.Id, goal)}";
        }

        Look.Hint(cell, hint);
        return cell;
    }
}
