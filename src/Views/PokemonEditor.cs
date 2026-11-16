using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using PKHeX.Core;
using PKHeXMac.Core;

namespace PKHeXMac.Views;

/// <summary>右边：编辑选中的宝可梦。改动立即写进（内存里的）存档，按 ⌘S 才写盘。</summary>
public sealed class PokemonEditor : UserControl
{
    private static PKM? _clipboard;

    private Session? _session;
    private SlotRef _slot;
    private PKM? _pk;
    private PKM? _original;
    private bool _loading;

    public event Action<SlotRef>? Changed;
    public event Action<string>? Status;

    // 顶部
    private readonly TextBlock _title = new() { FontSize = 17, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _badge = new() { CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 2), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _badgeText = new() { FontSize = 12, Foreground = Brushes.White };
    private readonly StackPanel _actions = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
    private readonly Button _paste;

    // 空格子
    private readonly StackPanel _emptyPanel = new() { Spacing = 10, Margin = new Thickness(0, 12) };
    private readonly SearchPicker _newSpecies = new() { Width = 220, Watermark = "输入名字搜索，例如：烈咬陆鲨" };
    private readonly NumericUpDown _newLevel = Ui.Number(1, 100, 110);
    private readonly Button _emptyPaste;

    // 编辑页
    private readonly TabControl _tabs = new();

    // 基本
    private readonly SearchPicker _species = new() { Width = 220 };
    private readonly ComboBox _form = new() { Width = 220 };
    private readonly DockPanel _formRow;
    private readonly TextBox _nickname = new() { Width = 220 };
    private readonly NumericUpDown _level = Ui.Number(1, 100);
    private readonly NumericUpDown _exp = Ui.Number(0, 2_000_000, 160);
    private readonly ComboBox _nature = new() { Width = 220 };
    private readonly ComboBox _ability = new() { Width = 220 };
    private readonly SearchPicker _held = new() { Width = 220 };
    private readonly ComboBox _gender = new() { Width = 120 };
    private readonly CheckBox _shiny = new() { Content = "闪光 ★" };
    private readonly ComboBox _ball = new() { Width = 220 };
    private readonly NumericUpDown _friendship = Ui.Number(0, 255);
    private readonly TextBlock _friendLabel = Ui.Label("亲密度");
    private readonly TextBlock _basicNote = Ui.Hint("");

    // 能力
    private readonly TextBlock[] _base = new TextBlock[6];
    private readonly NumericUpDown[] _iv = new NumericUpDown[6];
    private readonly NumericUpDown[] _ev = new NumericUpDown[6];
    private readonly TextBlock[] _stat = new TextBlock[6];
    private readonly TextBlock _evTotal = new() { VerticalAlignment = VerticalAlignment.Center };

    // 招式
    private readonly SearchPicker[] _move = new SearchPicker[4];
    private readonly ComboBox[] _ppUps = new ComboBox[4];
    private readonly TextBlock[] _pp = new TextBlock[4];

    // 训练家
    private readonly TextBox _ot = new() { Width = 200 };
    private readonly NumericUpDown _tid = Ui.Number(0, 65535);
    private readonly NumericUpDown _sid = Ui.Number(0, 65535);
    private readonly ComboBox _otGender = new() { Width = 120, ItemsSource = new[] { "男 ♂", "女 ♀" } };
    private readonly TextBlock _pid = new() { VerticalAlignment = VerticalAlignment.Center, FontFamily = new FontFamily("Menlo, monospace") };
    private readonly TextBlock _met = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _otNote = Ui.Hint("");

    // 合法性
    private readonly TextBox _report = new()
    {
        IsReadOnly = true,
        TextWrapping = TextWrapping.Wrap,
        AcceptsReturn = true,
        MinHeight = 300,
        FontSize = 12.5,
    };
    private readonly CheckBox _verbose = new() { Content = "显示详细检查项" };

    public PokemonEditor()
    {
        // 顶部
        _badge.Child = _badgeText;
        _paste = Ui.Button("粘贴", async (_, _) => await PasteAsync());
        _actions.Children.Add(Ui.Button("还原", (_, _) => Revert()));
        _actions.Children.Add(Ui.Button("复制", (_, _) => Copy()));
        _actions.Children.Add(_paste);
        _actions.Children.Add(Ui.Button("导出…", async (_, _) => await ExportAsync()));
        _actions.Children.Add(Ui.Button("导入…", async (_, _) => await ImportAsync()));
        _actions.Children.Add(Ui.Button("删除", async (_, _) => await DeleteAsync()));
        ToolTip.SetTip(_actions.Children[0], "撤销对这只宝可梦的所有修改（回到选中它时的样子）");

        var titleRow = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(_actions, Dock.Right);
        titleRow.Children.Add(_actions);
        titleRow.Children.Add(Ui.Row(10, _title, _badge));

        // 空格子
        _newLevel.Value = 50;
        _newSpecies.Picked += _ => { };
        _emptyPaste = Ui.Button("粘贴复制的宝可梦", async (_, _) => await PasteAsync());
        _emptyPanel.Children.Add(Ui.Hint("这是空位置。选一个种类就能新建一只（训练家自动设为你，招式按等级自动配好）。"));
        _emptyPanel.Children.Add(Ui.Field("种类", _newSpecies));
        _emptyPanel.Children.Add(Ui.Field("等级", _newLevel));
        _emptyPanel.Children.Add(Ui.Row(8,
            Ui.Button("新建宝可梦", (_, _) => CreateNew(), accent: true),
            _emptyPaste,
            Ui.Button("导入文件…", async (_, _) => await ImportAsync())));

        // 基本
        _formRow = Ui.Field("形态", _form);
        var resetNick = Ui.Button("恢复默认", (_, _) => Edit(pk => _session!.ResetNickname(pk), full: true));
        ToolTip.SetTip(resetNick, "取消昵称，名字变回种类名");
        var genderRow = Ui.Row(16, _gender, _shiny);
        var basic = Ui.Column(2,
            Ui.Field("种类", _species),
            _formRow,
            Ui.Field("昵称", Ui.Row(6, _nickname, resetNick)),
            Ui.Field("等级", Ui.Row(12, _level, Ui.Label("经验值", 46), _exp)),
            Ui.Field("性格", _nature),
            Ui.Field("特性", _ability),
            Ui.Field("持有物", _held),
            Ui.Field("性别", genderRow),
            Ui.Field("精灵球", _ball),
            MakeFriendRow(),
            new Border { Height = 6 },
            _basicNote);

        // 能力
        var statGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("70,70,150,150,80"),
            RowDefinitions = new RowDefinitions(string.Join(",", Enumerable.Repeat("36", 7))),
        };
        AddCell(statGrid, 0, 0, Ui.Label("能力"));
        AddCell(statGrid, 0, 1, Ui.Label("种族值"));
        AddCell(statGrid, 0, 2, Ui.Label("个体值 IV"));
        AddCell(statGrid, 0, 3, Ui.Label("努力值 EV"));
        AddCell(statGrid, 0, 4, Ui.Label("能力值"));
        for (int i = 0; i < 6; i++)
        {
            int index = i;
            _base[i] = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Opacity = 0.75 };
            _stat[i] = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold };
            _iv[i] = Ui.Number(0, 31, 136);
            _ev[i] = Ui.Number(0, 255, 136);
            _iv[i].ValueChanged += (_, e) => Edit(pk => PkmEdit.SetIV(pk, index, (int)(e.NewValue ?? 0)));
            _ev[i].ValueChanged += (_, e) => Edit(pk => PkmEdit.SetEV(pk, index, (int)(e.NewValue ?? 0)));
            AddCell(statGrid, i + 1, 0, new TextBlock { Text = Names.StatNames[i], VerticalAlignment = VerticalAlignment.Center });
            AddCell(statGrid, i + 1, 1, _base[i]);
            AddCell(statGrid, i + 1, 2, _iv[i]);
            AddCell(statGrid, i + 1, 3, _ev[i]);
            AddCell(statGrid, i + 1, 4, _stat[i]);
        }
        var stats = Ui.Column(10,
            statGrid,
            Ui.Row(10, Ui.Label("努力值合计", 76), _evTotal),
            Ui.Row(8,
                Ui.Button("个体值全满", (_, _) => Edit(PkmEdit.MaxIVs, full: true), accent: true),
                Ui.Button("随机个体值", (_, _) => Edit(pk => pk.SetRandomIVs(), full: true)),
                Ui.Button("努力值清零", (_, _) => Edit(PkmEdit.ClearEVs, full: true))),
            Ui.Hint("努力值每项最多 255，合计最多 510（超过游戏里也能用，但合法性检查会报错）。"));

        // 招式
        var moveGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("60,250,120,90"),
            RowDefinitions = new RowDefinitions("30,40,40,40,40"),
        };
        AddCell(moveGrid, 0, 1, Ui.Label("招式"));
        AddCell(moveGrid, 0, 2, Ui.Label("PP 提升"));
        AddCell(moveGrid, 0, 3, Ui.Label("PP"));
        for (int i = 0; i < 4; i++)
        {
            int index = i;
            _move[i] = new SearchPicker { Width = 230, Watermark = "（无）" };
            _move[i].Picked += o => Edit(pk => PkmEdit.SetMove(pk, index, (ushort)o.Value));
            _ppUps[i] = new ComboBox { Width = 100, ItemsSource = new[] { "0", "1", "2", "3" } };
            _ppUps[i].SelectionChanged += (_, _) =>
            {
                if (_ppUps[index].SelectedIndex >= 0)
                    Edit(pk => { PkmEdit.SetPPUps(pk, index, _ppUps[index].SelectedIndex); pk.HealPPIndex(index); });
            };
            _pp[i] = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            AddCell(moveGrid, i + 1, 0, new TextBlock { Text = $"招式 {i + 1}", VerticalAlignment = VerticalAlignment.Center, Opacity = 0.75 });
            AddCell(moveGrid, i + 1, 1, _move[i]);
            AddCell(moveGrid, i + 1, 2, _ppUps[i]);
            AddCell(moveGrid, i + 1, 3, _pp[i]);
        }
        var moves = Ui.Column(10,
            moveGrid,
            Ui.Row(8,
                Ui.Button("按等级推荐招式", (_, _) => Edit(PkmEdit.SetSuggestedMoves, full: true)),
                Ui.Button("PP 提升全满", (_, _) => Edit(pk => pk.SetMaximumPPUps(), full: true)),
                Ui.Button("回满 PP", (_, _) => Edit(pk => pk.HealPP(), full: true))),
            Ui.Hint("招式框里直接打字搜索，例如输入“地震”。想清空一个招式就选“(无)”。"));

        // 训练家
        var mine = Ui.Button("设为我的宝可梦", (_, _) => Edit(pk => _session!.SetOwnerToSave(pk), full: true), accent: true);
        ToolTip.SetTip(mine, "把原训练家名字、ID 改成这个存档的主人（交换来的宝可梦不再“不听话”）");
        var ot = Ui.Column(2,
            Ui.Field("原训练家", _ot),
            Ui.Field("性别", _otGender),
            Ui.Field("表 ID", _tid),
            Ui.Field("里 ID", _sid),
            Ui.Field("PID", _pid),
            Ui.Field("相遇", _met),
            new Border { Height = 8 },
            Ui.Row(8, mine),
            new Border { Height = 6 },
            _otNote,
            Ui.Hint("三~五代的“闪光”由 PID 和训练家 ID 共同决定，改 ID 可能让闪光变化。"));

        // 合法性
        var legal = new DockPanel();
        var legalTop = Ui.Row(12, Ui.Button("重新检查", (_, _) => UpdateReport()), _verbose);
        legalTop.Margin = new Thickness(0, 0, 0, 8);
        DockPanel.SetDock(legalTop, Dock.Top);
        legal.Children.Add(legalTop);
        var legalHint = Ui.Hint("用金手指或修改器做出来的宝可梦一般都“不合法”，单机自己玩不影响，只影响联机/传到新作。");
        DockPanel.SetDock(legalHint, Dock.Bottom);
        legalHint.Margin = new Thickness(0, 8, 0, 0);
        legal.Children.Add(legalHint);
        legal.Children.Add(_report);
        _verbose.IsCheckedChanged += (_, _) => UpdateReport();

        _tabs.ItemsSource = new[]
        {
            Tab("基本", basic),
            Tab("能力值", stats),
            Tab("招式", moves),
            Tab("训练家", ot),
            Tab("合法性", legal),
        };
        _tabs.SelectionChanged += (_, _) =>
        {
            if (_tabs.SelectedIndex == 4)
                UpdateReport();
        };

        WireBasicEvents();

        var root = new DockPanel { Margin = new Thickness(16, 12, 16, 12) };
        DockPanel.SetDock(titleRow, Dock.Top);
        root.Children.Add(titleRow);
        var body = new Panel();
        body.Children.Add(_emptyPanel);
        body.Children.Add(_tabs);
        root.Children.Add(body);
        Content = root;
        ShowNothing();
    }

    private Control MakeFriendRow()
    {
        var dock = new DockPanel { Margin = new Thickness(0, 3) };
        DockPanel.SetDock(_friendLabel, Dock.Left);
        dock.Children.Add(_friendLabel);
        dock.Children.Add(Ui.Row(8, _friendship, Ui.Button("拉满", (_, _) => { _friendship.Value = 255; })));
        return dock;
    }

    private static TabItem Tab(string header, Control content) => new()
    {
        Header = header,
        FontSize = 14,
        Content = new ScrollViewer
        {
            Content = new Border { Padding = new Thickness(4, 12, 4, 4), Child = content },
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
        },
    };

    private static void AddCell(Grid g, int row, int col, Control c)
    {
        Grid.SetRow(c, row);
        Grid.SetColumn(c, col);
        g.Children.Add(c);
    }

    private void WireBasicEvents()
    {
        _species.Picked += o => Edit(pk => PkmEdit.ChangeSpecies(pk, (ushort)o.Value, _session!), full: true);
        _form.SelectionChanged += (_, _) =>
        {
            if (_form.SelectedIndex >= 0)
                Edit(pk => { pk.Form = (byte)_form.SelectedIndex; }, full: true);
        };
        _nickname.LostFocus += (_, _) => CommitNickname();
        _nickname.KeyDown += (_, e) => { if (e.Key == Key.Enter) CommitNickname(); };
        _level.ValueChanged += (_, e) => Edit(pk => pk.CurrentLevel = (byte)Math.Clamp((int)(e.NewValue ?? 1), 1, 100), full: false, after: SyncLevelExp);
        _exp.ValueChanged += (_, e) => Edit(pk => pk.EXP = (uint)Math.Clamp((long)(e.NewValue ?? 0), 0, MaxExp(pk)), full: false, after: SyncLevelExp);
        _nature.SelectionChanged += (_, _) =>
        {
            if (_nature.SelectedIndex >= 0)
                Edit(pk => PkmEdit.SetNature(pk, (Nature)_nature.SelectedIndex), full: true);
        };
        _ability.SelectionChanged += (_, _) =>
        {
            if (_ability.SelectedIndex >= 0)
                Edit(pk => PkmEdit.SetAbilityIndex(pk, _ability.SelectedIndex), full: true);
        };
        _held.Picked += o => Edit(pk => pk.HeldItem = o.Value);
        _gender.SelectionChanged += (_, _) =>
        {
            if (_gender.SelectedIndex is 0 or 1)
                Edit(pk => PkmEdit.SetGender(pk, (byte)_gender.SelectedIndex), full: true);
        };
        _shiny.IsCheckedChanged += (_, _) => Edit(pk => PkmEdit.SetShiny(pk, _shiny.IsChecked == true), full: true);
        _ball.SelectionChanged += (_, _) =>
        {
            if (_ball.SelectedItem is Option o)
                Edit(pk => pk.Ball = (byte)o.Value);
        };
        _friendship.ValueChanged += (_, e) => Edit(pk => pk.CurrentFriendship = (byte)Math.Clamp((int)(e.NewValue ?? 0), 0, 255));

        _ot.LostFocus += (_, _) => CommitOT();
        _ot.KeyDown += (_, e) => { if (e.Key == Key.Enter) CommitOT(); };
        _otGender.SelectionChanged += (_, _) =>
        {
            if (_otGender.SelectedIndex is 0 or 1)
                Edit(pk => pk.OriginalTrainerGender = (byte)_otGender.SelectedIndex);
        };
        _tid.ValueChanged += (_, e) => Edit(pk => pk.TID16 = (ushort)(e.NewValue ?? 0), full: true);
        _sid.ValueChanged += (_, e) => Edit(pk => pk.SID16 = (ushort)(e.NewValue ?? 0), full: true);
    }

    private static uint MaxExp(PKM pk) => Experience.GetEXP(100, pk.PersonalInfo.EXPGrowth);

    // ───────────── 载入 ─────────────

    public void Load(Session session, SlotRef slot)
    {
        bool newSession = !ReferenceEquals(_session, session);
        _session = session;
        _slot = slot;
        if (newSession)
            LoadLists();

        if (session.IsEmpty(slot))
        {
            _pk = null;
            _original = null;
            _title.Text = slot.IsParty ? $"队伍 · 空位" : $"{session.BoxName(slot.Box)} · 第 {slot.Index + 1} 格（空）";
            _badge.IsVisible = false;
            _actions.IsVisible = false;
            _tabs.IsVisible = false;
            _emptyPanel.IsVisible = true;
            _emptyPaste.IsEnabled = _clipboard is not null;
            return;
        }

        _pk = session.Get(slot);
        _original = _pk.Clone();
        _emptyPanel.IsVisible = false;
        _tabs.IsVisible = true;
        _actions.IsVisible = true;
        _paste.IsEnabled = _clipboard is not null;
        Populate();
    }

    public void SelectTab(int index) => _tabs.SelectedIndex = index;

#if DEBUG
    /// <summary>开发自测：像用户操作一样改控件，走完整的事件流程。</summary>
    public void DebugAct(string action)
    {
        var kv = action.Split(':', 2);
        int n = kv.Length > 1 && int.TryParse(kv[1], out var v) ? v : 0;
        switch (kv[0])
        {
            case "nature": _nature.SelectedIndex = n; break;
            case "shiny": _shiny.IsChecked = _shiny.IsChecked != true; break;
            case "level": _level.Value = n; break;
            case "ability": _ability.SelectedIndex = n; break;
            case "gender": _gender.SelectedIndex = n; break;
            case "iv0": _iv[0].Value = n; break;
            case "ev5": _ev[5].Value = n; break;
            case "species": _species.SelectedItem = _species.Options.First(o => o.Value == n); break;
            case "move3": _move[3].SelectedItem = _move[3].Options.First(o => o.Value == n); break;
            case "held": _held.SelectedItem = _held.Options.First(o => o.Value == n); break;
            case "nick": _nickname.Text = kv[1]; CommitNickname(); break;
            case "newspecies": _newSpecies.SelectedItem = _newSpecies.Options.First(o => o.Value == n); CreateNew(); break;
        }
    }
#endif

    public void ShowNothing()
    {
        _pk = null;
        _title.Text = "";
        _badge.IsVisible = false;
        _actions.IsVisible = false;
        _tabs.IsVisible = false;
        _emptyPanel.IsVisible = false;
    }

    private void LoadLists()
    {
        var src = GameInfo.FilteredSources;
        var species = Names.ToOptions(src.Species.Where(s => s.Value > 0));
        _species.Options = species;
        _newSpecies.Options = species;
        var moves = Names.ToOptions(src.Moves);
        foreach (var m in _move)
            m.Options = moves;
        _held.Options = Names.ToOptions(src.Items);
        _ball.ItemsSource = Names.ToOptions(src.Balls.Where(b => b.Value > 0));
        _nature.ItemsSource = Enumerable.Range(0, 25).Select(Names.NatureLabel).ToList();
    }

    private void Populate()
    {
        if (_pk is not { } pk || _session is null)
            return;
        _loading = true;
        try
        {
            var slotName = _slot.IsParty ? $"队伍 {_slot.Index + 1}" : $"{_session.BoxName(_slot.Box)} · 第 {_slot.Index + 1} 格";
            _title.Text = $"{(pk.IsEgg ? "蛋" : Names.Species(pk.Species))}　{slotName}";

            // 基本
            _species.SetValue(pk.Species, Names.Species(pk.Species));
            var forms = FormConverter.GetFormList(pk.Species, Names.S.Types, Names.S.forms, GameInfo.GenderSymbolUnicode, pk.Context);
            int formCount = Math.Max(forms.Length, pk.PersonalInfo.FormCount);
            _formRow.IsVisible = formCount > 1;
            _form.ItemsSource = Enumerable.Range(0, formCount)
                .Select(i => i < forms.Length && !string.IsNullOrWhiteSpace(forms[i]) ? forms[i] : $"形态 {i}")
                .ToList();
            _form.SelectedIndex = pk.Form < formCount ? pk.Form : -1;
            _nickname.Text = _session.GetNickname(pk);
            _level.Value = pk.CurrentLevel;
            _exp.Maximum = MaxExp(pk);
            _exp.Value = pk.EXP;

            bool hasNature = pk.Format >= 3;
            _nature.IsEnabled = hasNature;
            _nature.SelectedIndex = hasNature ? (int)pk.Nature : -1;

            var pi = pk.PersonalInfo;
            bool hasAbility = pk.Format >= 3;
            _ability.IsEnabled = hasAbility;
            if (hasAbility)
            {
                int count = pk.Format >= 5 ? pi.AbilityCount : Math.Min(2, pi.AbilityCount);
                _ability.ItemsSource = Enumerable.Range(0, count).Select(i =>
                {
                    var id = pi.GetAbilityAtIndex(i);
                    var slotText = i == 2 ? "隐藏特性" : $"特性 {i + 1}";
                    return $"{Names.Ability(id)}（{slotText}）";
                }).ToList();
                _ability.SelectedIndex = Math.Min(PkmEdit.GetAbilityIndex(pk), count - 1);
            }
            else
            {
                _ability.ItemsSource = Array.Empty<string>();
            }

            _held.SetValue(pk.HeldItem, Names.Item(pk.HeldItem));
            bool dual = PkmEdit.IsDualGender(pk);
            _gender.ItemsSource = dual
                ? new[] { "♂ 雄", "♀ 雌" }
                : new[] { pk.Gender switch { 0 => "♂ 只有雄性", 1 => "♀ 只有雌性", _ => "无性别" } };
            _gender.SelectedIndex = dual ? Math.Min((int)pk.Gender, 1) : 0;
            _gender.IsEnabled = dual;
            _shiny.IsChecked = pk.IsShiny;
            _ball.SelectedItem = (_ball.ItemsSource as List<Option>)?.FirstOrDefault(o => o.Value == pk.Ball);
            _friendLabel.Text = pk.IsEgg ? "孵化步数" : "亲密度";
            _friendship.Value = pk.CurrentFriendship;

            var notes = new List<string>();
            if (_session.UseChineseTable)
                notes.Add("名字按《白金 简体中文版》的汉化码表读写。");
            if (_session.HasUnknownHackEncoding)
                notes.Add("这个汉化版的中文编码不认识，中文昵称会显示成乱码（不影响其他修改，不改昵称就不会动它）。");
            if (pk.Format is 3 or 4)
                notes.Add("三、四代的性格、性别、特性、闪光都由 PID 决定，改其中一项会重新生成 PID，其余几项会保持不变。");
            _basicNote.Text = string.Join("\n", notes);

            // 能力
            for (int i = 0; i < 6; i++)
            {
                _iv[i].Maximum = pk.MaxIV;
                _ev[i].Maximum = pk.MaxEV;
                _iv[i].Value = PkmEdit.GetIV(pk, i);
                _ev[i].Value = PkmEdit.GetEV(pk, i);
            }

            // 招式
            for (int i = 0; i < 4; i++)
            {
                var m = PkmEdit.GetMove(pk, i);
                _move[i].SetValue(m, m == 0 ? "" : Names.Move(m));
                _ppUps[i].SelectedIndex = Math.Clamp(PkmEdit.GetPPUps(pk, i), 0, 3);
            }

            // 训练家
            _ot.Text = _session.GetOT(pk);
            _otGender.SelectedIndex = Math.Min((int)pk.OriginalTrainerGender, 1);
            _tid.Value = pk.TID16;
            _sid.Value = pk.SID16;
            bool mine = pk.ID32 == _session.Sav.ID32;
            _otNote.Text = mine ? "这只是你自己的宝可梦。" : "这只的训练家 ID 和存档主人不同（交换/外来的），等级高时在游戏里可能不听话。";
        }
        finally
        {
            _loading = false;
        }
        UpdateDerived();
    }

    /// <summary>刷新那些随其他字段变化的显示（能力值、PP、徽章……）。</summary>
    private void UpdateDerived()
    {
        if (_pk is not { } pk)
            return;
        var pi = pk.PersonalInfo;
        var stats = PkmEdit.GetStats(pk);
        for (int i = 0; i < 6; i++)
        {
            _base[i].Text = PkmEdit.GetBase(pi, i).ToString();
            _stat[i].Text = stats[i].ToString();
        }
        int total = PkmEdit.EVTotal(pk);
        int max = PkmEdit.MaxEVTotal(pk);
        _evTotal.Text = max == int.MaxValue ? total.ToString() : $"{total} / {max}";
        if (total > max)
            _evTotal.Foreground = Brushes.OrangeRed;
        else
            _evTotal.ClearValue(TextBlock.ForegroundProperty);

        for (int i = 0; i < 4; i++)
        {
            var m = PkmEdit.GetMove(pk, i);
            _pp[i].Text = m == 0 ? "" : $"{PkmEdit.GetPP(pk, i)} / {pk.GetMovePP(m, PkmEdit.GetPPUps(pk, i))}";
        }

        _pid.Text = $"{pk.PID:X8}";
        try
        {
            _met.Text = $"{pk.GetLocationString(false)}（Lv.{pk.MetLevel}）";
        }
        catch
        {
            _met.Text = $"地点 #{pk.MetLocation}";
        }

        var legal = PkmEdit.IsLegal(pk);
        _badge.IsVisible = legal is not null;
        _badgeText.Text = legal == true ? "合法" : "不合法";
        _badge.Background = new SolidColorBrush(Color.Parse(legal == true ? "#2E9E5B" : "#C9633A"));
        ToolTip.SetTip(_badge, "PKHeX 合法性检查，详情看“合法性”页");

        if (_tabs.SelectedIndex == 4)
            UpdateReport();
    }

    private void UpdateReport()
    {
        if (_pk is { } pk)
            _report.Text = PkmEdit.LegalityReport(pk, _verbose.IsChecked == true);
    }

    private void SyncLevelExp()
    {
        if (_pk is not { } pk)
            return;
        _loading = true;
        _level.Value = pk.CurrentLevel;
        _exp.Value = pk.EXP;
        _loading = false;
    }

    // ───────────── 修改 ─────────────

    /// <summary>改一下当前宝可梦并写回存档。full = 改完整体刷新界面（例如换种类）。</summary>
    private void Edit(Action<PKM> change, bool full = false, Action? after = null)
    {
        if (_loading || _pk is null || _session is null)
            return;
        try
        {
            change(_pk);
            _pk.RefreshChecksum();
            Commit();
        }
        catch (Exception ex)
        {
            Status?.Invoke("修改失败：" + ex.Message);
        }
        if (full)
            Populate();
        else
            UpdateDerived();
        after?.Invoke();
    }

    private void Commit()
    {
        if (_pk is null || _session is null)
            return;
        _slot = _session.Set(_slot, _pk);
        Changed?.Invoke(_slot);
    }

    private void CommitNickname()
    {
        if (_loading || _pk is null || _session is null)
            return;
        var text = _nickname.Text ?? "";
        if (text == _session.GetNickname(_pk))
            return;
        if (!_session.TrySetNickname(_pk, text, out var error))
        {
            Status?.Invoke("昵称没改成：" + error);
            _nickname.Text = _session.GetNickname(_pk);
            return;
        }
        Edit(_ => { }, full: true);
    }

    private void CommitOT()
    {
        if (_loading || _pk is null || _session is null)
            return;
        var text = _ot.Text ?? "";
        if (text == _session.GetOT(_pk))
            return;
        if (!_session.TrySetOT(_pk, text, out var error))
        {
            Status?.Invoke("训练家名字没改成：" + error);
            _ot.Text = _session.GetOT(_pk);
            return;
        }
        Edit(_ => { }, full: true);
    }

    private void Revert()
    {
        if (_original is null || _session is null)
            return;
        _pk = _original.Clone();
        Commit();
        Populate();
        Status?.Invoke("已还原这只宝可梦");
    }

    private void CreateNew()
    {
        if (_session is null)
            return;
        if (_newSpecies.Value <= 0)
        {
            Status?.Invoke("先选一个种类");
            return;
        }
        var level = (byte)Math.Clamp(Ui.ValueOf(_newLevel), 1, 100);
        var pk = _session.CreatePokemon((ushort)_newSpecies.Value, level);
        _slot = _session.Set(_slot, pk);
        Changed?.Invoke(_slot);
        Load(_session, _slot);
        Status?.Invoke($"已新建 {Names.Species(pk.Species)} Lv.{level}");
    }

    private void Copy()
    {
        if (_pk is null)
            return;
        _clipboard = _pk.Clone();
        _paste.IsEnabled = true;
        Status?.Invoke($"已复制 {Names.Species(_pk.Species)}，选别的格子点“粘贴”");
    }

    private async Task PasteAsync()
    {
        if (_clipboard is null || _session is null)
            return;
        if (!await PlaceAsync(_clipboard.Clone(), "粘贴"))
            return;
    }

    private async Task<bool> PlaceAsync(PKM incoming, string verb)
    {
        if (_session is null || TopLevel.GetTopLevel(this) is not Window owner)
            return false;
        var sav = _session.Sav;
        PKM pk = incoming;
        if (incoming.GetType() != sav.PKMType)
        {
            var converted = EntityConverter.ConvertToType(incoming, sav.PKMType, out var result);
            if (converted is null)
            {
                await Dialog.Info(owner, $"无法{verb}", $"这只宝可梦不能放进这个存档（{result}）。");
                return false;
            }
            pk = converted;
        }
        if (_pk is not null)
        {
            var r = await Dialog.Show(owner, $"{verb}到这里？", $"会覆盖当前位置的 {Names.Species(_pk.Species)}。", "取消", "覆盖");
            if (r != 1)
                return false;
        }
        _slot = _session.Set(_slot, pk);
        Changed?.Invoke(_slot);
        Load(_session, _slot);
        Status?.Invoke($"已{verb} {Names.Species(pk.Species)}");
        return true;
    }

    private async Task DeleteAsync()
    {
        if (_pk is null || _session is null || TopLevel.GetTopLevel(this) is not Window owner)
            return;
        if (!_session.CanDelete(_slot))
        {
            await Dialog.Info(owner, "不能删除", "队伍里至少要留一只宝可梦。");
            return;
        }
        var name = Names.Species(_pk.Species);
        var r = await Dialog.Show(owner, $"删除 {name}？", "删除后这个位置会变空（保存存档之前，重新打开存档可以找回）。", "取消", "删除");
        if (r != 1)
            return;
        _session.Delete(_slot);
        Changed?.Invoke(_slot);
        Load(_session, _slot.IsParty ? SlotRef.Party(Math.Min(_slot.Index, _session.Sav.PartyCount - 1)) : _slot);
        Status?.Invoke($"已删除 {name}");
    }

    private async Task ExportAsync()
    {
        if (_pk is null || TopLevel.GetTopLevel(this) is not { } top)
            return;
        var ext = _pk.Extension;
        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "导出宝可梦",
            SuggestedFileName = $"{Names.Species(_pk.Species)}.{ext}",
            DefaultExtension = ext,
            FileTypeChoices = [new FilePickerFileType($"{ext.ToUpperInvariant()} 文件") { Patterns = [$"*.{ext}"] }],
        });
        var path = file?.TryGetLocalPath();
        if (path is null)
            return;
        var buffer = new byte[_pk.SIZE_PARTY];
        _pk.WriteDecryptedDataParty(buffer);
        await File.WriteAllBytesAsync(path, buffer);
        Status?.Invoke($"已导出到 {path}");
    }

    private async Task ImportAsync()
    {
        if (_session is null || TopLevel.GetTopLevel(this) is not { } top)
            return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "导入宝可梦文件（.pk3 / .pk4 / .pk5 …）",
            AllowMultiple = false,
        });
        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (path is null)
            return;
        var data = await File.ReadAllBytesAsync(path);
        var pk = EntityFormat.GetFromBytes(data, _session.Sav.Context);
        if (pk is null)
        {
            Status?.Invoke("这个文件不是宝可梦数据");
            return;
        }
        await PlaceAsync(pk, "导入");
    }
}
