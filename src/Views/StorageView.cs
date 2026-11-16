using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using PKHeX.Core;
using PKHeXMac.Core;

namespace PKHeXMac.Views;

/// <summary>左边：队伍 6 格 + 电脑盒子。</summary>
public sealed class StorageView : UserControl
{
    private Session? _session;
    private readonly Button[] _party = new Button[6];
    private Button[] _box = [];
    private readonly UniformGrid _boxGrid = new() { Columns = 6 };
    private readonly ComboBox _boxPicker = new() { Width = 180 };
    private int _currentBox;
    private SlotRef? _selected;
    private bool _loading;

    public event Action<SlotRef>? SlotSelected;

    public StorageView()
    {
        var partyGrid = new UniformGrid { Columns = 3 };
        for (int i = 0; i < 6; i++)
        {
            int index = i;
            var b = MakeSlotButton(132, 54);
            b.Click += (_, _) => Select(SlotRef.Party(index));
            _party[i] = b;
            partyGrid.Children.Add(b);
        }

        var prev = new Button { Content = "◀", Width = 36, HorizontalContentAlignment = HorizontalAlignment.Center };
        var next = new Button { Content = "▶", Width = 36, HorizontalContentAlignment = HorizontalAlignment.Center };
        prev.Click += (_, _) => ShowBox(_currentBox - 1);
        next.Click += (_, _) => ShowBox(_currentBox + 1);
        _boxPicker.SelectionChanged += (_, _) =>
        {
            if (!_loading && _boxPicker.SelectedIndex >= 0)
                ShowBox(_boxPicker.SelectedIndex);
        };

        var panel = new StackPanel { Spacing = 4, Margin = new Thickness(14, 10, 10, 10) };
        panel.Children.Add(Ui.Header("队伍"));
        panel.Children.Add(partyGrid);
        panel.Children.Add(new Border { Height = 10 });
        var boxHeader = Ui.Row(6, Ui.Header("电脑盒子"));
        panel.Children.Add(boxHeader);
        panel.Children.Add(Ui.Row(6, prev, _boxPicker, next));
        panel.Children.Add(_boxGrid);
        panel.Children.Add(Ui.Hint("点任意格子查看/修改；空格子可以新建宝可梦。★ = 闪光"));

        Content = new ScrollViewer { Content = panel };
    }

    private static Button MakeSlotButton(double width, double height)
    {
        var b = new Button
        {
            Width = width,
            Height = height,
            Margin = new Thickness(2),
            Padding = new Thickness(4, 2),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        b.Classes.Add("slot");
        return b;
    }

    public void Load(Session session)
    {
        _session = session;
        int slots = session.Sav.BoxSlotCount;
        _boxGrid.Children.Clear();
        _box = new Button[slots];
        _boxGrid.Columns = slots % 6 == 0 ? 6 : 5;
        for (int i = 0; i < slots; i++)
        {
            int index = i;
            var b = MakeSlotButton(66, 52);
            b.Click += (_, _) => Select(SlotRef.InBox(_currentBox, index));
            _box[i] = b;
            _boxGrid.Children.Add(b);
        }
        _loading = true;
        _boxPicker.ItemsSource = Enumerable.Range(0, session.Sav.BoxCount).Select(session.BoxName).ToList();
        _loading = false;
        _currentBox = -1;
        _selected = null;
        ShowBox(Math.Clamp(session.Sav.CurrentBox, 0, session.Sav.BoxCount - 1));
        RefreshParty();
    }

    public void ShowBox(int box)
    {
        if (_session is null)
            return;
        int count = _session.Sav.BoxCount;
        box = ((box % count) + count) % count;
        _currentBox = box;
        _loading = true;
        _boxPicker.SelectedIndex = box;
        _loading = false;
        RefreshBox();
    }

    public void RefreshAll()
    {
        RefreshParty();
        RefreshBox();
    }

    public void RefreshParty()
    {
        if (_session is null)
            return;
        var sav = _session.Sav;
        for (int i = 0; i < 6; i++)
        {
            var pk = i < sav.PartyCount ? sav.GetPartySlotAtIndex(i) : null;
            SetButton(_party[i], pk, wide: true, emptyText: i == sav.PartyCount ? "＋ 空位" : "空");
            Mark(_party[i], _selected is { IsParty: true } s && s.Index == i);
        }
    }

    public void RefreshBox()
    {
        if (_session is null || _currentBox < 0)
            return;
        for (int i = 0; i < _box.Length; i++)
        {
            var pk = _session.Sav.GetBoxSlotAtIndex(_currentBox, i);
            SetButton(_box[i], pk.Species == 0 ? null : pk, wide: false, emptyText: "");
            Mark(_box[i], _selected is { IsParty: false } s && s.Box == _currentBox && s.Index == i);
        }
    }

    public void Select(SlotRef slot)
    {
        if (_session is null)
            return;
        if (slot.IsParty && slot.Index > _session.Sav.PartyCount)
            slot = SlotRef.Party(_session.Sav.PartyCount); // 队伍不能空着中间的位置
        if (!slot.IsParty && slot.Box != _currentBox)
            ShowBox(slot.Box);
        _selected = slot;
        RefreshAll();
        SlotSelected?.Invoke(slot);
    }

    private static void Mark(Button b, bool selected)
    {
        if (selected)
            b.Classes.Add("selected");
        else
            b.Classes.Remove("selected");
    }

    private void SetButton(Button b, PKM? pk, bool wide, string emptyText)
    {
        if (pk is null || pk.Species == 0)
        {
            b.Content = new TextBlock { Text = emptyText, Opacity = 0.45, FontSize = 12 };
            ToolTip.SetTip(b, null);
            return;
        }
        var name = pk.IsEgg ? "蛋" : Names.Species(pk.Species);
        var mark = (pk.IsShiny ? "★" : "") + (pk.Gender switch { 0 => "♂", 1 => "♀", _ => "" });
        var line2 = pk.IsEgg ? "" : $"Lv.{pk.CurrentLevel} {mark}";
        var stack = new StackPanel { Spacing = 0, HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(new TextBlock
        {
            Text = name,
            FontSize = wide ? 13 : 11.5,
            FontWeight = FontWeight.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        if (pk.IsShiny)
            ((TextBlock)stack.Children[0]).Foreground = new SolidColorBrush(Color.Parse("#E0A100"));
        stack.Children.Add(new TextBlock
        {
            Text = line2,
            FontSize = wide ? 11.5 : 10.5,
            Opacity = 0.7,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        b.Content = stack;

        var nick = _session!.GetNickname(pk);
        var tip = $"{name}  Lv.{pk.CurrentLevel}";
        if (pk.IsNicknamed && !string.IsNullOrWhiteSpace(nick))
            tip += $"\n昵称：{nick}";
        if (pk.HeldItem != 0)
            tip += $"\n持有：{Names.Item(pk.HeldItem)}";
        ToolTip.SetTip(b, tip);
    }
}
