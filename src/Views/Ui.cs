using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using PKHeXMac.Core;

namespace PKHeXMac.Views;

/// <summary>写界面用的小工具。</summary>
public static class Ui
{
    public static TextBlock Label(string text, double width = 76) => new()
    {
        Text = text,
        Width = width,
        VerticalAlignment = VerticalAlignment.Center,
        Opacity = 0.75,
    };

    public static TextBlock Header(string text) => new()
    {
        Text = text,
        FontSize = 13,
        FontWeight = FontWeight.SemiBold,
        Margin = new Thickness(0, 4, 0, 6),
    };

    public static TextBlock Hint(string text) => new()
    {
        Text = text,
        FontSize = 12,
        Opacity = 0.65,
        TextWrapping = TextWrapping.Wrap,
    };

    /// <summary>“标签 + 控件” 一行。</summary>
    public static DockPanel Field(string label, Control control, double labelWidth = 76)
    {
        var dock = new DockPanel { Margin = new Thickness(0, 3) };
        var l = Label(label, labelWidth);
        DockPanel.SetDock(l, Dock.Left);
        dock.Children.Add(l);
        control.HorizontalAlignment = HorizontalAlignment.Left;
        dock.Children.Add(control);
        return dock;
    }

    public static NumericUpDown Number(decimal min, decimal max, double width = 130) => new()
    {
        Minimum = min,
        Maximum = max,
        Increment = 1,
        FormatString = "0",
        Width = width,
        HorizontalAlignment = HorizontalAlignment.Left,
        ParsingNumberStyle = System.Globalization.NumberStyles.Integer,
        ClipValueToMinMax = true,
    };

    public static Button Button(string text, EventHandler<RoutedEventArgs> click, bool accent = false)
    {
        var b = new Button { Content = text };
        b.Click += click;
        if (accent)
            b.Classes.Add("accent");
        return b;
    }

    public static StackPanel Row(double spacing, params Control[] children)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = spacing };
        foreach (var c in children)
            p.Children.Add(c);
        return p;
    }

    public static StackPanel Column(double spacing, params Control[] children)
    {
        var p = new StackPanel { Orientation = Orientation.Vertical, Spacing = spacing };
        foreach (var c in children)
            p.Children.Add(c);
        return p;
    }

    public static int ValueOf(NumericUpDown n) => (int)(n.Value ?? 0);
}

/// <summary>
/// 可以打字搜索的下拉框（种类、招式、道具几百项，用滚动选太慢）。
/// 支持中文任意位置匹配：输入“鲨”就能找到“烈咬陆鲨”。
/// </summary>
public sealed class SearchPicker : AutoCompleteBox
{
    protected override Type StyleKeyOverride => typeof(AutoCompleteBox);

    private List<Option> _options = [];
    private Option? _current;
    private bool _suppress;

    public event Action<Option>? Picked;

    public SearchPicker()
    {
        FilterMode = AutoCompleteFilterMode.Contains;
        MinimumPrefixLength = 0;
        MinimumPopulateDelay = TimeSpan.Zero;
        MaxDropDownHeight = 360;
        IsTextCompletionEnabled = false;
        MinWidth = 180;
        HorizontalAlignment = HorizontalAlignment.Left;

        SelectionChanged += (_, _) =>
        {
            if (_suppress)
                return;
            if (SelectedItem is Option o && !ReferenceEquals(o, _current))
            {
                _current = o;
                Picked?.Invoke(o);
            }
        };
        GotFocus += (_, _) =>
        {
            // 聚焦时全选，直接打字就是搜索
            if (this.GetVisualDescendants().OfType<TextBox>().FirstOrDefault() is { } tb)
                tb.SelectAll();
        };
        LostFocus += (_, _) => ResolveTypedText();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
                ResolveTypedText();
        };
    }

    public IReadOnlyList<Option> Options
    {
        get => _options;
        set
        {
            _options = value as List<Option> ?? value.ToList();
            _suppress = true;
            ItemsSource = _options;
            _suppress = false;
        }
    }

    public int Value => _current?.Value ?? 0;

    public void SetValue(int value, string? fallbackText = null)
    {
        _suppress = true;
        _current = _options.FirstOrDefault(o => o.Value == value);
        SelectedItem = _current;
        Text = _current?.Text ?? fallbackText ?? "";
        _suppress = false;
    }

    private void ResolveTypedText()
    {
        var text = (Text ?? "").Trim();
        if (_current is not null && text == _current.Text)
            return;
        Option? match = _options.FirstOrDefault(o => o.Text == text);
        if (match is null && text.Length > 0)
        {
            var hits = _options.Where(o => o.Text.Contains(text, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
            if (hits.Count == 1)
                match = hits[0];
        }
        if (match is not null && !ReferenceEquals(match, _current))
        {
            _suppress = true;
            _current = match;
            SelectedItem = match;
            Text = match.Text;
            _suppress = false;
            Picked?.Invoke(match);
            return;
        }
        // 没匹配上就恢复原来的
        _suppress = true;
        Text = _current?.Text ?? "";
        _suppress = false;
    }
}

/// <summary>简单的弹窗。按钮从左到右排列，最后一个是主按钮。返回按下的序号，关窗返回 -1。</summary>
public static class Dialog
{
    public static async Task<int> Show(Window owner, string title, string message, params string[] buttons)
    {
        if (buttons.Length == 0)
            buttons = ["好"];
        var win = new Window
        {
            Title = title,
            Width = 440,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
        };
        var panel = new StackPanel { Margin = new Thickness(22), Spacing = 18 };
        panel.Children.Add(new TextBlock { Text = title, FontSize = 15, FontWeight = FontWeight.SemiBold });
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, LineHeight = 20 });
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        for (int i = 0; i < buttons.Length; i++)
        {
            int index = i;
            var b = new Button { Content = buttons[i], MinWidth = 76, HorizontalContentAlignment = HorizontalAlignment.Center };
            if (i == buttons.Length - 1)
            {
                b.Classes.Add("accent");
                b.IsDefault = true;
            }
            b.Click += (_, _) => win.Close(index);
            row.Children.Add(b);
        }
        panel.Children.Add(row);
        win.Content = panel;
        var result = await win.ShowDialog<object?>(owner);
        return result is int r ? r : -1;
    }

    public static Task Info(Window owner, string title, string message) => Show(owner, title, message, "好");
}
