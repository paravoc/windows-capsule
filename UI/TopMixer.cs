using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Core;
using static System.Windows.Visibility;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    MixerView? mixer;

    Button MixerShortcut()
    {
        var glyph = new TextBlock { Text = "\uE767", FontFamily = Symbols, FontSize = 14, FontWeight = FontWeights.Normal };
        var label = new TextBlock { Text = "Микшер", FontSize = 12, Margin = new Thickness(6, 0, 0, 0) };
        var button = new Button
        {
            Content = Row(glyph, label), Width = 86, Height = 25, Padding = new Thickness(3, 0, 3, 0),
            ToolTip = "Громкость приложений и выбор выхода · колёсико меняет общую громкость"
        };
        AutomationProperties.SetName(button, label.Text);
        button.Click += (_, _) => Page(27);
        button.PreviewMouseWheel += Wheel;
        return button;
    }

    void MixerPage(StackPanel pnl)
    {
        mixer = new(this, pnl);
        if (App.Checking) mixer.Show(MixerPreview());
        else refresh = mixer.Refresh;
    }

    void StopMixer()
    {
        if (mixer == null) return;
        mixer = null;
        refresh = null;
    }

    sealed class MixerView
    {
        readonly TopWindow host;
        readonly StackPanel channels = new();
        readonly UniformGrid devices = new();
        readonly TextBlock notice = T("Ищу устройства…", 12, false, Gray);
        readonly List<MixerRow> sliders = [];
        readonly Dictionary<string, AudioMixer.Change> pending = [];
        AudioMixer.Snapshot current = AudioMixer.Snapshot.Empty;
        long nextRead, errorUntil;
        int revision;
        bool reading, writing;

        public MixerView(TopWindow window, StackPanel page)
        {
            host = window;
            var settings = B("Звук Windows ↗", () => window.Launch("ms-settings:sound"), 109, font: 11);
            var devicesPage = B("Устройства", () => window.Page(10), 85, font: 11);
            settings.Height = devicesPage.Height = 25;
            settings.Foreground = Gray;
            devicesPage.Foreground = S.Tint ? Blue : Brushes.White;
            var title = T("Микшер", 17, true);
            host.PullFrom(title, AudioPart);
            var heading = Pair(title, Row(devicesPage, settings));
            heading.Margin = new(5, 0, 0, 3);
            page.Children.Add(heading);
            page.Children.Add(devices);
            notice.HorizontalAlignment = HorizontalAlignment.Center;
            notice.Margin = new(0, 5, 0, 5);
            page.Children.Add(notice);
            page.Children.Add(channels);
        }

        public async void Refresh()
        {
            if (reading || writing || App.Checking || Environment.TickCount64 < nextRead) return;
            reading = true;
            int stamp = revision;
            nextRead = Environment.TickCount64 + 950;
            var state = await Task.Run(AudioMixer.Read);
            reading = false;
            if (host.mixer == this && stamp == revision && !channels.IsMouseCaptureWithin)
                Show(state);
        }

        void Error(string text)
        {
            notice.Visibility = Visible;
            notice.Text = text;
            notice.Foreground = Amber;
            errorUntil = Environment.TickCount64 + 4800;
        }

        async void Select(string id)
        {
            if (App.Checking || host.mixer != this || writing || current.Selected == id) return;
            revision++;
            writing = true;
            devices.IsEnabled = channels.IsEnabled = false;
            var ok = await Task.Run(() => AudioMixer.Select(id));
            if (host.mixer != this) return;
            if (!ok) Error("Сменить выход не удалось. Открой «Звук Windows».");
            else errorUntil = 0;
            var state = await Task.Run(AudioMixer.Read);
            if (host.mixer != this) return;
            writing = false;
            devices.IsEnabled = channels.IsEnabled = true;
            Show(state);
        }

        async void Edit(string key, int? level, bool? muted)
        {
            if (App.Checking || host.mixer != this) return;
            if (level is int percent) host.ChannelWave(percent);
            revision++;
            // Coalesce rapid slider edits without losing a simultaneous mute.
            pending.TryGetValue(key, out var old);
            pending[key] = new(current.Selected, key, level ?? old.Level, muted ?? old.Muted);
            if (writing) return;
            writing = true;
            devices.IsEnabled = false;
            while (pending.Count != 0)
            {
                var edits = pending.Values.ToArray();
                pending.Clear();
                bool ok = await Task.Run(() =>
                {
                    bool applied = true;
                    foreach (var edit in edits) applied &= AudioMixer.Apply(edit);
                    return applied;
                });
                if (!ok && host.mixer == this) Error("Уровень не изменён. Проверь устройство и приложение.");
                await Task.Delay(28);
            }
            writing = false;
            devices.IsEnabled = true;
            nextRead = 0;
        }

        public void Show(AudioMixer.Snapshot state)
        {
            if (state.Selected != current.Selected || !state.Outputs.SequenceEqual(current.Outputs))
            {
                devices.Children.Clear();
                devices.Columns = state.Outputs.Length == 1 ? 1 : 2;
                foreach (var item in state.Outputs)
                {
                    bool selected = item.Id == state.Selected;
                    string hint = selected ? "Основной выход" : "Выбрать для музыки и игр";
                    var button = B("", () => Select(item.Id), tip: hint + " · " + item.Name);
                    var ink = selected ? Brushes.Black : Brushes.White;
                    var glyph = T(selected ? "\uE73E" : "\uE767", 13, false, ink);
                    glyph.FontFamily = Symbols;
                    glyph.Margin = new(0, 0, 7, 0);
                    var label = T(item.Name, 12, true, ink);
                    label.MaxWidth = devices.Columns == 1 ? 326 : 146;
                    button.Content = Row(glyph, label);
                    AutomationProperties.SetName(button, hint + " · " + item.Name);
                    if (selected) button.Background = S.Tint ? Blue : Brushes.White;
                    devices.Children.Add(button);
                }
            }

            current = state;
            if (Environment.TickCount64 >= errorUntil)
            {
                notice.Foreground = Gray;
                notice.Visibility = state.Master == null ? Visible : Collapsed;
                notice.Text = state.Outputs.Length == 0 ? "Нет подключённых устройств вывода" : "Выбери устройство вывода";
            }

            if (state.Master == null)
            {
                channels.Children.Clear();
                sliders.Clear();
                return;
            }
            AudioMixer.Channel[] rows = [state.Master, ..state.Apps];
            if (sliders.Count == rows.Length && sliders.Select(s => s.Key).SequenceEqual(rows.Select(c => c.Key)))
            {
                for (int i = 0; i < rows.Length; i++) sliders[i].Update(rows[i]);
                return;
            }

            sliders.Clear();
            channels.Children.Clear();
            foreach (var item in rows)
            {
                var row = new MixerRow(item, Edit);
                sliders.Add(row);
                channels.Children.Add(row.Card);
                if (item.Key == "")
                {
                    var label = T(state.Apps.Length == 0 ? "Запусти звук в приложении, чтобы оно появилось здесь" : "Приложения",
                        11.5, false, Gray);
                    label.Margin = new(7, 4, 0, 3);
                    channels.Children.Add(label);
                }
            }
        }
    }

    sealed class MixerRow
    {
        readonly Slider slider = new()
        {
            Minimum = 0, Maximum = 100, IsMoveToPointEnabled = true, SmallChange = 1, LargeChange = 5,
            IsSnapToTickEnabled = true, TickFrequency = 1, Opacity = 0, Cursor = Cursors.Hand, Height = 24
        };
        readonly TextBlock percent = T("", 12, true);
        readonly TextBlock label;
        readonly Button mute;
        readonly Border track = new() { Height = 5, CornerRadius = new(3), Background = Paint("#37373D") };
        readonly Border fill = new() { Height = 5, CornerRadius = new(3), HorizontalAlignment = HorizontalAlignment.Left };
        readonly Border thumb = new() { Width = 11, Height = 11, CornerRadius = new(6), HorizontalAlignment = HorizontalAlignment.Left };
        readonly Brush accent;
        bool quiet, syncing;
        public string Key { get; }
        public Border Card { get; }

        public MixerRow(AudioMixer.Channel item, Action<string,int?,bool?> edit)
        {
            Key = item.Key;
            bool master = Key == "";
            accent = !S.Tint ? Brushes.White : master ? Blue : Mint;
            label = T(item.Name, 12, true);
            label.Width = 99;
            label.Margin = new(4, 0, 3, 0);
            mute = Icon("", "Звук", () => { SetQuiet(!quiet); edit(Key, null, quiet); }, 27, 15);
            percent.Width = 42;
            percent.TextAlignment = TextAlignment.Right;
            var control = new Grid { Margin = new(3, 0, 3, 0) };
            control.Children.Add(track);
            control.Children.Add(fill);
            control.Children.Add(thumb);
            control.Children.Add(slider);
            control.SizeChanged += (_, _) => Draw();
            slider.IsKeyboardFocusedChanged += (_, _) => Draw();
            slider.ValueChanged += (_, _) =>
            {
                Draw();
                if (!syncing) edit(Key, (int)slider.Value, null);
            };
            slider.PreviewMouseWheel += (_, e) =>
            {
                slider.Value = Math.Clamp(slider.Value + 2 * Math.Sign(e.Delta), 0, 100);
                e.Handled = true;
            };

            var line = new DockPanel();
            var left = Row(mute, label);
            DockPanel.SetDock(left, Dock.Left);
            DockPanel.SetDock(percent, Dock.Right);
            line.Children.Add(left);
            line.Children.Add(percent);
            line.Children.Add(control);
            Card = Box(line, master ? 36 : 31, 8);
            Update(item);
        }

        void Draw()
        {
            double x = Math.Max(0, slider.ActualWidth - thumb.Width) * slider.Value / 100;
            fill.Width = x + thumb.Width / 2;
            thumb.Margin = new(x, 0, 0, 0);
            thumb.Background = quiet ? Gray : Brushes.White;
            track.Height = fill.Height = slider.IsKeyboardFocused ? 8 : 5;
            percent.Text = $"{slider.Value:0}%";
        }

        void SetQuiet(bool muted)
        {
            quiet = muted;
            mute.Content = muted ? "\uE74F" : "\uE767";
            mute.ToolTip = (muted ? "Включить звук" : "Выключить звук") + " · " + label.Text;
            AutomationProperties.SetName(mute, (string)mute.ToolTip);
            mute.Foreground = percent.Foreground = fill.Background = muted ? Gray : accent;
            Draw();
        }

        public void Update(AudioMixer.Channel channel)
        {
            label.ToolTip = label.Text = channel.Name;
            AutomationProperties.SetName(slider, "Громкость · " + channel.Name);
            syncing = true;
            slider.Value = channel.Level;
            syncing = false;
            SetQuiet(channel.Muted);
        }
    }

    static AudioMixer.Snapshot MixerPreview() => new(
        [new("phones", "Наушники"), new("speakers", "Динамики")],
        "phones", new("", "Общая", 68, false),
        [new("browser", "Браузер", 42, false), new("music", "Музыка", 77, false),
         new("telegram", "Telegram", 32, true), new("system", "Звуки Windows", 15, false)]);

    void MixerChecks(Action<bool, string> check)
    {
        AudioMixer.Channel[] sessions = [new("a", "Игры", 20, true), new("a", "Игры", 60, false), new("b", "Игры", 45, true)];
        var grouped = AudioMixer.Group(sessions);
        check(grouped.Length == 2 && grouped[0] is { Level: 60, Muted: false } && grouped[1].Muted,
            "Mixer groups duplicate app sessions and keeps unrelated sessions with identical labels distinct");
        var writes = new List<(string Key, int? Level, bool? Mute)>();
        var test = new MixerRow(sessions[0], (key, level, mute) => writes.Add((key, level, mute)));
        test.Update(sessions[1]);
        check(writes.Count == 0, "Mixer refresh does not write system levels");
        var line = (DockPanel)test.Card.Child;
        var slider = line.Children.OfType<Grid>().Single().Children.OfType<Slider>().Single();
        slider.Value = 72;
        var mute = line.Children.OfType<StackPanel>().Single().Children.OfType<Button>().Single();
        mute.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        mute.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        check(writes.SequenceEqual([("a", 72, null), ("a", null, true), ("a", null, false)]),
            "Mixer slider and mute address the intended channel independently");
        var panel = new StackPanel();
        var view = new MixerView(this, panel);
        view.Show(MixerPreview());
        var controls = panel.Children.OfType<StackPanel>().Single();
        var outputButtons = panel.Children.OfType<UniformGrid>().Single();
        check(outputButtons.Children.Count == 2 && controls.Children.Count == 6,
            "Output selector, master volume and four app channels");
        view.Show(AudioMixer.Snapshot.Empty);
        check(controls.Children.Count == 0 && outputButtons.Children.Count == 0 && panel.Children.OfType<TextBlock>().Single().Visibility == Visible,
            "Disconnecting the last output removes stale mixer controls");
    }
}
