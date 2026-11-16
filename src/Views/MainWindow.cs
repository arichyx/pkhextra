using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using PKHeXMac.Core;

namespace PKHeXMac.Views;

public sealed class MainWindow : Window
{
    private Session? _session;
    private bool _closeConfirmed;

    private readonly Panel _welcome = new();
    private readonly DockPanel _main = new();
    private readonly TabControl _mainTabs = new();
    private readonly StorageView _storage = new() { Width = 440 };
    private readonly PokemonEditor _editor = new();
    private readonly BagView _bag = new();
    private readonly TrainerView _trainer = new();
    private readonly TextBlock _fileLabel = new() { VerticalAlignment = VerticalAlignment.Center, Opacity = 0.8 };
    private readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center, Opacity = 0.8, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Border _banner = new();
    private readonly Button _saveButton;
    private readonly Button _saveAsButton;
    private readonly StackPanel _recentList = new() { Spacing = 8 };

    public MainWindow()
    {
        Title = "PKHeX Mac";
        Width = 1220;
        Height = 800;
        MinWidth = 1040;
        MinHeight = 660;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = new FontFamily("PingFang SC, .AppleSystemUIFont, Helvetica Neue");

        AddStyles();

        // ── 顶栏 ──
        _saveButton = Ui.Button("保存", async (_, _) => await SaveAsync(false), accent: true);
        ToolTip.SetTip(_saveButton, "保存（⌘S）。会先把原存档备份一份。");
        var toolbar = new DockPanel { Margin = new Thickness(14, 10, 14, 8) };
        _saveAsButton = Ui.Button("另存为…", async (_, _) => await SaveAsync(true));
        var left = Ui.Row(8,
            Ui.Button("打开存档…", async (_, _) => await PickAndOpenAsync()),
            _saveButton,
            _saveAsButton,
            new Border { Width = 8 },
            _fileLabel);
        toolbar.Children.Add(left);

        // ── DeSmuME 提醒 ──
        _banner.Background = new SolidColorBrush(Color.Parse("#33E0A100"));
        _banner.BorderBrush = new SolidColorBrush(Color.Parse("#E0A100"));
        _banner.BorderThickness = new Thickness(0, 1);
        _banner.Padding = new Thickness(14, 8);
        _banner.Child = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Text = "DeSmuME 正在用这个存档运行游戏。保存修改前，请先在模拟器里卸载 ROM（或退出模拟器），" +
                   "否则游戏下次存档会覆盖你的修改。保存后重新载入 ROM，在标题画面选“继续游戏”，不要读即时存档。",
        };
        _banner.IsVisible = false;

        // ── 状态栏 ──
        var statusBar = new Border
        {
            Padding = new Thickness(14, 6),
            BorderThickness = new Thickness(0, 1, 0, 0),
            BorderBrush = new SolidColorBrush(Color.Parse("#30808080")),
            Child = _status,
        };

        // ── 主体 ──
        var pokemonPage = new DockPanel();
        var divider = new Border { Width = 1, Background = new SolidColorBrush(Color.Parse("#30808080")) };
        DockPanel.SetDock(_storage, Dock.Left);
        DockPanel.SetDock(divider, Dock.Left);
        pokemonPage.Children.Add(_storage);
        pokemonPage.Children.Add(divider);
        pokemonPage.Children.Add(_editor);

        _mainTabs.ItemsSource = new[]
        {
            new TabItem { Header = "宝可梦", Content = pokemonPage, FontSize = 17 },
            new TabItem { Header = "背包", Content = _bag, FontSize = 17 },
            new TabItem { Header = "训练家", Content = _trainer, FontSize = 17 },
        };
        _mainTabs.Padding = new Thickness(14, 0);
        _mainTabs.SelectionChanged += (_, _) =>
        {
            // 从背包/训练家切回来时刷新一下
            if (_mainTabs.SelectedIndex == 0)
                _storage.RefreshAll();
        };

        var mainHost = new DockPanel();
        DockPanel.SetDock(_banner, Dock.Top);
        mainHost.Children.Add(_banner);
        mainHost.Children.Add(_mainTabs);

        var body = new Panel();
        body.Children.Add(_welcome);
        body.Children.Add(mainHost);
        mainHost.IsVisible = false;
        _main.Tag = mainHost;

        var root = new DockPanel();
        DockPanel.SetDock(toolbar, Dock.Top);
        DockPanel.SetDock(statusBar, Dock.Bottom);
        root.Children.Add(toolbar);
        root.Children.Add(statusBar);
        root.Children.Add(body);
        Content = root;

        BuildWelcome();

        // ── 事件 ──
        _storage.SlotSelected += slot =>
        {
            if (_session is not null)
                _editor.Load(_session, slot);
        };
        _editor.Changed += _ => _storage.RefreshAll();
        _editor.Status += SetStatus;
        _bag.Status += SetStatus;
        _trainer.Status += SetStatus;
        _trainer.TrainerChanged += UpdateTitle;

        BuildMenu();
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.S, KeyModifiers.Meta), Command = new Relay(async () => await SaveAsync(false)) });
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.O, KeyModifiers.Meta), Command = new Relay(async () => await PickAndOpenAsync()) });

        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DropEvent, OnDrop);

        Closing += OnClosing;

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        timer.Tick += (_, _) => UpdateBanner();
        timer.Start();

        UpdateTitle();
        SetStatus("把 .dsv / .sav 存档拖进窗口，或者点“打开存档”。");
    }

    private void AddStyles()
    {
        var accent = new SolidColorBrush(Color.Parse("#3B82F6"));
        Styles.Add(new Style(x => x.OfType<Button>().Class("slot"))
        {
            Setters =
            {
                new Setter(Button.BorderThicknessProperty, new Thickness(1)),
                new Setter(Button.BorderBrushProperty, new SolidColorBrush(Color.Parse("#30808080"))),
            },
        });
        Styles.Add(new Style(x => x.OfType<Button>().Class("slot").Class("selected"))
        {
            Setters =
            {
                new Setter(Button.BorderThicknessProperty, new Thickness(2)),
                new Setter(Button.BorderBrushProperty, accent),
                new Setter(Button.BackgroundProperty, new SolidColorBrush(Color.Parse("#333B82F6"))),
            },
        });
    }

    private void BuildMenu()
    {
        var file = new NativeMenu();
        var open = new NativeMenuItem("打开存档…") { Gesture = new KeyGesture(Key.O, KeyModifiers.Meta) };
        open.Click += async (_, _) => await PickAndOpenAsync();
        var save = new NativeMenuItem("保存") { Gesture = new KeyGesture(Key.S, KeyModifiers.Meta) };
        save.Click += async (_, _) => await SaveAsync(false);
        var saveAs = new NativeMenuItem("另存为…") { Gesture = new KeyGesture(Key.S, KeyModifiers.Meta | KeyModifiers.Shift) };
        saveAs.Click += async (_, _) => await SaveAsync(true);
        var backups = new NativeMenuItem("打开备份文件夹");
        backups.Click += (_, _) => RevealFolder(Session.BackupFolder);
        var reload = new NativeMenuItem("重新读取存档（放弃未保存的修改）");
        reload.Click += async (_, _) =>
        {
            if (_session is not null)
            {
                _closeConfirmed = false;
                var path = _session.FilePath;
                if (_session.Dirty && await Dialog.Show(this, "放弃修改？", "未保存的修改会丢失。", "取消", "放弃并重新读取") != 1)
                    return;
                Open(path);
            }
        };
        file.Add(open);
        file.Add(save);
        file.Add(saveAs);
        file.Add(new NativeMenuItemSeparator());
        file.Add(reload);
        file.Add(backups);

        var menu = new NativeMenu { new NativeMenuItem("文件") { Menu = file } };
        NativeMenu.SetMenu(this, menu);
    }

    // ───────────── 欢迎页 ─────────────

    private void BuildWelcome()
    {
        var panel = new StackPanel { Spacing = 14, Margin = new Thickness(40, 30), MaxWidth = 720, HorizontalAlignment = HorizontalAlignment.Left };
        panel.Children.Add(new TextBlock { Text = "PKHeX Mac", FontSize = 28, FontWeight = FontWeight.Bold });
        panel.Children.Add(Ui.Hint("宝可梦存档编辑器（基于 PKHeX.Core 26.10.18）。支持 DeSmuME 的 .dsv 存档，以及 PKHeX 能识别的其它存档。"));
        panel.Children.Add(new Border { Height = 6 });
        panel.Children.Add(Ui.Header("DeSmuME 里的存档"));
        panel.Children.Add(_recentList);
        panel.Children.Add(new Border { Height = 6 });
        panel.Children.Add(Ui.Row(8, Ui.Button("打开其他存档…", async (_, _) => await PickAndOpenAsync())));
        panel.Children.Add(new Border { Height = 10 });
        panel.Children.Add(Ui.Hint(
            "使用流程：① 在 DeSmuME 里关闭游戏 → ② 这里打开存档、修改、⌘S 保存 → ③ 回模拟器重新载入 ROM，选“继续游戏”。\n" +
            $"每次保存前都会自动备份原存档到：{Session.BackupFolder}"));
        _welcome.Children.Add(new ScrollViewer { Content = panel });
        RefreshRecent();
    }

    private void RefreshRecent()
    {
        _recentList.Children.Clear();
        var saves = Session.FindDeSmuMESaves();
        if (saves.Count == 0)
        {
            _recentList.Children.Add(Ui.Hint("没找到（DeSmuME 的存档一般在 ~/Library/Application Support/DeSmuME/版本号/Battery/）。"));
            return;
        }
        foreach (var path in saves)
        {
            var text = new StackPanel { Spacing = 2 };
            text.Children.Add(new TextBlock { Text = Path.GetFileNameWithoutExtension(path), FontSize = 14, FontWeight = FontWeight.SemiBold });
            text.Children.Add(new TextBlock { Text = $"修改于 {File.GetLastWriteTime(path):yyyy-MM-dd HH:mm}", FontSize = 12, Opacity = 0.65 });
            var b = new Button
            {
                Content = text,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(14, 8),
                MinWidth = 420,
            };
            b.Click += async (_, _) => await OpenSave(path);
            _recentList.Children.Add(b);
        }
    }

    // ───────────── 打开 / 保存 ─────────────

    public async Task OpenSave(string path)
    {
        if (_session is { Dirty: true })
        {
            var r = await Dialog.Show(this, "当前存档还没保存", "打开另一个存档会丢掉现在的修改。", "取消", "不保存，直接打开");
            if (r != 1)
                return;
        }
        Open(path);
    }

    private void Open(string path)
    {
        var session = Session.TryLoad(path, out var error);
        if (session is null)
        {
            _ = Dialog.Info(this, "打不开这个存档", $"{Path.GetFileName(path)}\n\n{error}");
            return;
        }
        _session = session;
        session.DirtyChanged += UpdateTitle;

        _editor.ShowNothing();
        _storage.Load(session);
        _bag.Load(session);
        _trainer.Load(session);
        _welcome.IsVisible = false;
        ((Control)_main.Tag!).IsVisible = true;
        _mainTabs.SelectedIndex = 0;
        _storage.Select(SlotRef.Party(0));
        UpdateTitle();
        UpdateBanner();

        var msg = $"已打开 {Path.GetFileName(path)} —— {session.Summary}";
        if (session.UseChineseTable)
            msg += "（已启用白金汉化码表，中文名字可正常显示）";
        if (session.HasUnknownHackEncoding)
            msg += "（汉化版中文名字无法识别，会显示乱码，不影响其它修改）";
        SetStatus(msg);
#if DEBUG
        ApplyDebugView(Environment.GetEnvironmentVariable("PKHEXMAC_VIEW"));
#endif
    }

#if DEBUG
    // 开发时截图用：PKHEXMAC_VIEW="main=0;slot=box:2:20;edit=1"
    private void ApplyDebugView(string? spec)
    {
        if (string.IsNullOrWhiteSpace(spec))
            return;
        foreach (var part in spec.Split(';'))
        {
            var kv = part.Split('=', 2);
            if (kv.Length != 2)
                continue;
            switch (kv[0])
            {
                case "main":
                    _mainTabs.SelectedIndex = int.Parse(kv[1]);
                    break;
                case "slot":
                    var a = kv[1].Split(':');
                    _storage.Select(a[0] == "party" ? SlotRef.Party(int.Parse(a[1])) : SlotRef.InBox(int.Parse(a[1]), int.Parse(a[2])));
                    break;
                case "edit":
                    _editor.SelectTab(int.Parse(kv[1]));
                    break;
                case "act":
                    _editor.DebugAct(kv[1]);
                    break;
                case "save":
                    _session?.Save(kv[1]);
                    break;
                case "dialog":
                    _ = Dialog.Show(this, "游戏还在 DeSmuME 里运行",
                        "DeSmuME 正在用这个存档运行游戏。现在保存的话，游戏里下次存档会把这次修改覆盖掉。\n\n请先在 DeSmuME 里卸载 ROM（或退出模拟器），再回来保存。",
                        "取消", "仍然保存");
                    break;
            }
        }
    }
#endif

    private async Task PickAndOpenAsync()
    {
        var start = Session.FindDeSmuMESaves().FirstOrDefault();
        IStorageFolder? folder = null;
        if (start is not null)
            folder = await StorageProvider.TryGetFolderFromPathAsync(Path.GetDirectoryName(start)!);
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "打开存档",
            AllowMultiple = false,
            SuggestedStartLocation = folder,
            FileTypeFilter =
            [
                new FilePickerFileType("存档文件") { Patterns = ["*.dsv", "*.sav", "*.srm", "*.bin", "*.dat", "*.bak", "*.*"] },
            ],
        });
        var path = files.FirstOrDefault()?.TryGetLocalPath();
        if (path is not null)
            await OpenSave(path);
    }

    private async Task<bool> SaveAsync(bool saveAs)
    {
        if (_session is null)
            return false;
        // 让正在输入的文字框先提交
        FocusManager?.ClearFocus();
        await Task.Delay(30);

        string? target = _session.FilePath;
        if (saveAs)
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "另存为",
                SuggestedFileName = Path.GetFileName(_session.FilePath),
                DefaultExtension = Path.GetExtension(_session.FilePath).TrimStart('.'),
            });
            target = file?.TryGetLocalPath();
            if (target is null)
                return false;
        }
        var emu = EmulatorStatus.None;
        if (!saveAs)
        {
            var path = target;
            emu = await Task.Run(() => DeSmuMEMonitor.Check(path));
            // 只有模拟器正拿着这个存档在跑游戏时才拦一下；卸载了 ROM、或者开的是别的游戏，都直接保存
            if (emu.IsPlayingThisSave)
            {
                var r = await Dialog.Show(this, "游戏还在 DeSmuME 里运行",
                    "DeSmuME 正在用这个存档运行游戏。现在保存的话，游戏里下次存档会把这次修改覆盖掉。\n\n" +
                    "请先在 DeSmuME 里卸载 ROM（或退出模拟器），再回来保存。",
                    "取消", "仍然保存");
                if (r != 1)
                    return false;
            }
        }

        try
        {
            var backup = _session.Save(target);
            var msg = backup is null ? $"已保存到 {target}" : $"已保存 ✓  原存档备份在：{backup}";
            if (emu.Running && emu.HoldsThisSave)
                msg = "已保存 ✓  回 DeSmuME 重新载入这个 ROM 就能看到修改。" + (backup is null ? "" : $"（原存档备份在：{backup}）");
            SetStatus(msg);
            UpdateBanner();
            return true;
        }
        catch (Exception ex)
        {
            await Dialog.Info(this, "保存失败", ex.Message);
            return false;
        }
    }

    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_closeConfirmed || _session is not { Dirty: true })
            return;
        e.Cancel = true;
        var r = await Dialog.Show(this, "还有修改没保存", "要保存到存档文件吗？", "不保存", "取消", "保存");
        if (r == 1 || r == -1)
            return;
        if (r == 2 && !await SaveAsync(false))
            return;
        _closeConfirmed = true;
        Close();
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
#pragma warning disable CS0618
        var file = e.Data.GetFiles()?.FirstOrDefault();
#pragma warning restore CS0618
        var path = file?.TryGetLocalPath();
        if (path is not null && File.Exists(path))
            await OpenSave(path);
    }

    // ───────────── 杂项 ─────────────

    private void UpdateTitle()
    {
        _saveButton.IsEnabled = _saveAsButton.IsEnabled = _session is not null;
        if (_session is null)
        {
            Title = "PKHeX Mac";
            _fileLabel.Text = "";
            return;
        }
        var dirty = _session.Dirty ? " •" : "";
        Title = $"PKHeX Mac — {Path.GetFileName(_session.FilePath)}{dirty}";
        _fileLabel.Text = $"{_session.Summary}{(_session.Dirty ? "　（有未保存的修改）" : "")}";
    }

    private bool _bannerChecking;

    private async void UpdateBanner()
    {
        if (_session is null)
        {
            _banner.IsVisible = false;
            return;
        }
        if (_bannerChecking)
            return;
        _bannerChecking = true;
        try
        {
            var path = _session.FilePath;
            var emu = await Task.Run(() => DeSmuMEMonitor.Check(path));
            _banner.IsVisible = _session is not null && emu.IsPlayingThisSave;
        }
        finally
        {
            _bannerChecking = false;
        }
    }

    private void SetStatus(string text) => _status.Text = text;

    private static void RevealFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        try
        {
            Process.Start(new ProcessStartInfo("open", $"\"{folder}\"") { UseShellExecute = false });
        }
        catch
        {
            // ignore
        }
    }
}

internal sealed class Relay(Func<Task> run) : System.Windows.Input.ICommand
{
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public async void Execute(object? parameter) => await run();
}
