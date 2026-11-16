using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using PKHeX.Core;
using PKHeXMac.Core;

namespace PKHeXMac.Views;

/// <summary>训练家：名字、金钱、代币、BP、游戏时间。</summary>
public sealed class TrainerView : UserControl
{
    private Session? _session;
    private bool _loading;
    private readonly StackPanel _panel = new() { Spacing = 2, Margin = new Thickness(20, 16), MaxWidth = 640, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };

    public event Action<string>? Status;
    public event Action? TrainerChanged;

    public TrainerView() => Content = new ScrollViewer { Content = _panel };

    public void Load(Session session)
    {
        _session = session;
        _panel.Children.Clear();
        var sav = session.Sav;
        _loading = true;

        _panel.Children.Add(Ui.Header("训练家"));
        _panel.Children.Add(Ui.Field("游戏", new TextBlock { Text = Names.GameName(sav.Version), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center }, 90));

        var name = new TextBox { Width = 200, Text = session.TrainerName };
        bool canRename = !session.HasUnknownHackEncoding;
        name.IsEnabled = canRename;
        void CommitName()
        {
            if (_loading || name.Text == session.TrainerName)
                return;
            var text = name.Text ?? "";
            if (session.UseChineseTable && sav is SAV4 s4)
            {
                if (!Gen4ChineseCodec.TrySetString(s4.OriginalTrainerTrash, text, sav.MaxStringLengthTrainer, sav.Language, out var error))
                {
                    Status?.Invoke("名字没改成：" + error);
                    name.Text = session.TrainerName;
                    return;
                }
            }
            else
            {
                if (text.Length > sav.MaxStringLengthTrainer)
                {
                    Status?.Invoke($"名字太长（最多 {sav.MaxStringLengthTrainer} 个字）");
                    name.Text = session.TrainerName;
                    return;
                }
                sav.OT = text;
            }
            session.MarkDirty();
            TrainerChanged?.Invoke();
            Status?.Invoke("训练家名字已修改（已有宝可梦的“原训练家”不会跟着变）");
        }
        name.LostFocus += (_, _) => CommitName();
        name.KeyDown += (_, e) => { if (e.Key == Key.Enter) CommitName(); };
        _panel.Children.Add(Ui.Field("名字", name, 90));
        if (!canRename)
            _panel.Children.Add(Ui.Hint("这个汉化版的中文编码不认识，名字只读。"));

        _panel.Children.Add(Ui.Field("表 ID / 里 ID", new TextBlock
        {
            Text = $"{sav.TID16:D5} / {sav.SID16:D5}",
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        }, 90));

        _panel.Children.Add(new Border { Height = 12 });
        _panel.Children.Add(Ui.Header("金钱与点数"));

        AddNumber("金钱", sav.Money, sav.MaxMoney, v => sav.Money = (uint)v);

        switch (sav)
        {
            case SAV4 s4:
                AddNumber("游戏币", (int)s4.Coin, sav.MaxCoins, v => s4.Coin = (uint)v);
                AddNumber("BP", s4.BP, 9999, v => s4.BP = v);
                break;
            case SAV5 s5:
                AddNumber("BP", s5.BattleSubway.BP, 9999, v => s5.BattleSubway.BP = v);
                break;
        }

        _panel.Children.Add(new Border { Height = 12 });
        _panel.Children.Add(Ui.Header("游戏时间"));
        var h = Ui.Number(0, 999, 130);
        var m = Ui.Number(0, 59, 120);
        var s = Ui.Number(0, 59, 120);
        h.Value = sav.PlayedHours;
        m.Value = sav.PlayedMinutes;
        s.Value = sav.PlayedSeconds;
        h.ValueChanged += (_, _) => Set(() => sav.PlayedHours = Ui.ValueOf(h));
        m.ValueChanged += (_, _) => Set(() => sav.PlayedMinutes = Ui.ValueOf(m));
        s.ValueChanged += (_, _) => Set(() => sav.PlayedSeconds = Ui.ValueOf(s));
        _panel.Children.Add(Ui.Row(8, h, Ui.Label("时", 20), m, Ui.Label("分", 20), s, Ui.Label("秒", 20)));

        _loading = false;
    }

    private void AddNumber(string label, long value, int max, Action<int> set)
    {
        var num = Ui.Number(0, max, 160);
        num.Value = Math.Clamp(value, 0, max);
        num.ValueChanged += (_, _) => Set(() => set(Ui.ValueOf(num)));
        var full = Ui.Button("拉满", (_, _) => num.Value = max);
        _panel.Children.Add(Ui.Field(label, Ui.Row(8, num, full, Ui.Label($"上限 {max:N0}", 120)), 90));
    }

    private void Set(Action apply)
    {
        if (_loading || _session is null)
            return;
        apply();
        _session.MarkDirty();
    }
}
