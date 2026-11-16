using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using PKHeX.Core;
using PKHeXMac.Core;

namespace PKHeXMac.Views;

/// <summary>背包：每个口袋一页。</summary>
public sealed class BagView : UserControl
{
    private readonly TabControl _tabs = new() { Margin = new Thickness(12, 8) };
    public event Action<string>? Status;

    public BagView() => Content = _tabs;

    public void Load(Session session)
    {
        var pages = new List<TabItem>();
        foreach (var pouch in session.Bag.Pouches)
        {
            var panel = new PouchPanel(session, pouch);
            panel.Status += s => Status?.Invoke(s);
            pages.Add(new TabItem { Header = PouchName(pouch.Type), FontSize = 14, Content = panel });
        }
        _tabs.ItemsSource = pages;
        _tabs.SelectedIndex = pages.Count > 0 ? 0 : -1;
    }

    public static string PouchName(InventoryType type) => type switch
    {
        InventoryType.Items => "道具",
        InventoryType.KeyItems => "重要物品",
        InventoryType.TMHMs => "招式机",
        InventoryType.Medicine => "药品",
        InventoryType.Berries => "树果",
        InventoryType.Balls => "精灵球",
        InventoryType.BattleItems => "对战道具",
        InventoryType.MailItems => "邮件",
        InventoryType.PCItems => "电脑",
        InventoryType.FreeSpace => "自由空间",
        InventoryType.ZCrystals => "Z 纯晶",
        InventoryType.Candy => "糖果",
        InventoryType.Treasure => "宝物",
        InventoryType.Ingredients => "食材",
        _ => type.ToString(),
    };
}

internal sealed class PouchPanel : DockPanel
{
    private readonly Session _session;
    private readonly InventoryPouch _pouch;
    private readonly List<(int Item, NumericUpDown Count)> _rows = [];
    private readonly StackPanel _list = new() { Spacing = 2 };
    private readonly SearchPicker _picker = new() { Width = 220, Watermark = "输入道具名搜索" };
    private readonly NumericUpDown _amount;
    private readonly TextBlock _capacity = new() { VerticalAlignment = VerticalAlignment.Center, Opacity = 0.7 };
    private readonly HashSet<int> _allowed;

    public event Action<string>? Status;

    public PouchPanel(Session session, InventoryPouch pouch)
    {
        _session = session;
        _pouch = pouch;
        _allowed = [.. pouch.GetAllItems().ToArray().Select(i => (int)i)];
        int max = Math.Max(1, pouch.MaxCount);
        _amount = Ui.Number(1, max, 120);
        _amount.Value = max;

        _picker.Options = _allowed
            .Where(i => i > 0 && !string.IsNullOrWhiteSpace(Names.Item(i)))
            .Select(i => new Option(Names.Item(i), i))
            .OrderBy(o => o.Value)
            .ToList();

        var add = Ui.Button("添加 / 设为这个数量", (_, _) => AddPicked(), accent: true);
        var top = Ui.Column(8,
            Ui.Row(8, _picker, Ui.Label("数量", 34), _amount, add),
            Ui.Row(8,
                Ui.Button("获得全部道具", (_, _) => GiveAll()),
                Ui.Button("全部设为这个数量", (_, _) => SetAllCounts()),
                Ui.Button("按名称排序", (_, _) => SortByName()),
                Ui.Button("清空", (_, _) => ClearAll()),
                _capacity));
        top.Margin = new Thickness(0, 10, 0, 10);
        SetDock(top, Dock.Top);
        Children.Add(top);

        if (pouch.Type == InventoryType.KeyItems)
        {
            var warn = Ui.Hint("提示：一次性拿全部重要物品可能让剧情/事件出现异常，建议只加需要的。");
            warn.Margin = new Thickness(0, 0, 0, 6);
            SetDock(warn, Dock.Top);
            Children.Add(warn);
        }

        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("260,140,60"), Margin = new Thickness(4, 0, 0, 4) };
        header.Children.Add(Ui.Label("道具", 200));
        var countHeader = Ui.Label("数量", 80);
        Grid.SetColumn(countHeader, 1);
        header.Children.Add(countHeader);
        SetDock(header, Dock.Top);
        Children.Add(header);

        Children.Add(new ScrollViewer { Content = _list });
        Rebuild();
    }

    private int MaxFor(int item) => _session.Bag.GetMaxCount(_pouch.Type, item);

    /// <summary>从口袋数据重建列表。</summary>
    private void Rebuild()
    {
        _rows.Clear();
        _list.Children.Clear();
        foreach (var it in _pouch.Items)
        {
            if (it.Index == 0 || it.Count <= 0 && !_allowed.Contains(it.Index))
                continue;
            AddRow(it.Index, it.Count);
        }
        UpdateCapacity();
    }

    private void AddRow(int item, int count)
    {
        var num = Ui.Number(0, Math.Max(1, MaxFor(item)), 120);
        num.Value = Math.Min(count, MaxFor(item) == 0 ? count : MaxFor(item));
        var entry = (item, num);
        num.ValueChanged += (_, _) => Commit();

        var name = new TextBlock
        {
            Text = Names.Item(item),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var remove = new Button { Content = "✕", Padding = new Thickness(8, 2) };
        ToolTip.SetTip(remove, "从口袋里拿掉");
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("260,140,60"), Margin = new Thickness(4, 0) };
        row.Children.Add(name);
        Grid.SetColumn(num, 1);
        row.Children.Add(num);
        Grid.SetColumn(remove, 2);
        row.Children.Add(remove);
        remove.Click += (_, _) =>
        {
            _rows.Remove(entry);
            _list.Children.Remove(row);
            Commit();
        };
        _rows.Add(entry);
        _list.Children.Add(row);
    }

    private void Commit()
    {
        var items = _rows.Select(r => (r.Item, Ui.ValueOf(r.Count))).ToList();
        var warn = _session.SetPouch(_pouch, items);
        if (warn is not null)
        {
            Status?.Invoke(warn);
            Rebuild();
        }
        UpdateCapacity();
    }

    private void UpdateCapacity() => _capacity.Text = $"  已用 {_rows.Count} / {_pouch.Items.Length} 格";

    private void AddPicked()
    {
        int item = _picker.Value;
        if (item <= 0)
        {
            Status?.Invoke("先在左边选一个道具");
            return;
        }
        int count = Math.Min(Ui.ValueOf(_amount), Math.Max(1, MaxFor(item)));
        var existing = _rows.FindIndex(r => r.Item == item);
        if (existing >= 0)
        {
            _rows[existing].Count.Value = count; // 会触发 Commit
            Status?.Invoke($"{Names.Item(item)} 数量设为 {count}");
            return;
        }
        if (_rows.Count >= _pouch.Items.Length)
        {
            Status?.Invoke("这个口袋满了，先删掉一些");
            return;
        }
        AddRow(item, count);
        Commit();
        Status?.Invoke($"已添加 {Names.Item(item)} ×{count}");
    }

    private void GiveAll()
    {
        Sync();
        _pouch.GiveAllItems(_session.Bag, Ui.ValueOf(_amount));
        _session.CommitBag();
        Rebuild();
        Status?.Invoke($"已获得“{BagView.PouchName(_pouch.Type)}”里的全部道具");
    }

    private void SetAllCounts()
    {
        Sync();
        _pouch.ModifyAllCount(_session.Bag, Ui.ValueOf(_amount));
        _session.CommitBag();
        Rebuild();
        Status?.Invoke("已把所有道具数量改好");
    }

    private void SortByName()
    {
        Sync();
        _pouch.SortByName(Names.S.itemlist);
        _session.CommitBag();
        Rebuild();
    }

    private void ClearAll()
    {
        _rows.Clear();
        _list.Children.Clear();
        Commit();
    }

    /// <summary>先把界面上的修改写进口袋数据，再做批量操作。</summary>
    private void Sync()
    {
        var items = _rows.Select(r => (r.Item, Ui.ValueOf(r.Count))).ToList();
        _session.SetPouch(_pouch, items);
    }
}
