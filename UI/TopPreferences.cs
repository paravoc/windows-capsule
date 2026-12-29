using DynamicIsland.Core;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    void BuildPreferences(StackPanel panel)
    {
        var title = T("Настройки", 17, true);
        var update = B("", () => Page(22), 117, "Версия " + UpdateService.Current);
        PullFrom(update,UpdatesPart);
        update.Height = 26;
        update.Margin = new(0);
        AutomationProperties.SetName(update, "Обновления");
        var header = Pair(title, update);
        header.Height = 32;
        header.Margin = new(5, 0, 3, 0);
        panel.Children.Add(header);
        bool? prepared = null;
        refresh = () =>
        {
            if (prepared == updater.Prepared) return;
            prepared = updater.Prepared;
            var ink = !S.Tint ? Brushes.White : updater.Prepared ? Mint : Blue;
            update.Background = !S.Tint ? Paint("#202024") : Paint(updater.Prepared ? "#10291F" : "#112438");
            update.Content = Row(Symbol(updater.Prepared ? "\uE896" : "\uE72C", 12, ink),
                T(updater.Prepared ? "  Обновить" : "  Обновления", 11.5, true, ink));
        };

        var groups = new UniformGrid { Rows = 2, Columns = 2 };
        panel.Children.Add(groups);
        void Group(string name, Brush color, params (string glyph, string label, Action open, string? part)[] links)
        {
            var heading = T(name, 11.5, true, Gray);
            heading.Margin = new(7, 0, 0, 0);
            heading.Height = 23;
            var list = new StackPanel();
            foreach (var (glyph, label, open, part) in links)
            {
                var icon = Symbol(glyph, 13, S.Tint ? color : Gray);
                icon.Width = 22;
                var line = Row(icon, T(label, 12));
                line.HorizontalAlignment = HorizontalAlignment.Left;
                var link = NoteRow(Pair(line, Symbol("\uE76C", 8.5, Gray)), open, label);
                if(part!=null)PullFrom(link,part);
                link.Padding = new(9, 0, 9, 0);
                link.Height = 28;
                list.Children.Add(link);
            }
            var card = new Border
            {
                Background = (Brush)FindResource("Card"), CornerRadius = new(13),
                Child = list, Padding = new(1, 2, 1, 2)
            };
            groups.Children.Add(new StackPanel { Margin = new(3, 0, 3, 3), Children = { heading, card } });
        }

        Group("Островок", Blue,
            ("\uE7F4", "Экран и запуск", () => Page(15), LayoutPart),
            ("\uE912", "Вид и движение", () => Page(7), DesignPart),
            ("\uE9D9", "Что показывать", () => IslandPreferences(panel), null));
        Group("Уведомления", Gold,
            ("\uEA8F", "Уведомления Windows", () => Page(9), BellPart),
            ("\uE724", "Telegram", () => Page(25), TelegramPart),
            ("\uE77F", "Буфер обмена", () => Page(21), ClipboardPart));
        Group("Звук и устройства", Mint,
            ("\uE767", "Микшер", () => Page(27), AudioPart),
            ("\uE720", "Микрофон и камера", () => Page(10), SensorPart),
            ("\uEBA0", "Заряд устройств", () => Page(28), ChargePart));
        Group("Инструменты", Violet,
            ("\uE7FC", "Игры и загрузки", () => Page(6), GamePart),
            ("\uE706", "Погода", () => Page(29), WeatherPart),
            ("\uE765", "Горячие клавиши", () => Page(16), KeysPart));
    }

    void IslandPreferences(StackPanel panel)
    {
        refresh = null;
        var c = panel.Children;
        c.Clear();
        var header = Pair(T("Что показывать", 17, true), B("←  Настройки", () => Page(8), 112));
        header.Margin = new(5, 0, 0, 0);
        c.Add(header);
        void Section(string title)
        {
            var label = T(title, 11.5, true, S.Tint ? Blue : Gray);
            label.Height = 20;
            label.Margin = new(5, 0, 0, 0);
            c.Add(label);
        }
        Section("Индикаторы и заметки");
        c.Add(Switch("Индикатор VPN", S.VpnIndicator, v => { S.VpnIndicator = v; Compact(); }));
        c.Add(Switch("Следить за зарядом устройств", S.PeripheralPower, v =>
        {
            S.PeripheralPower = v;
            ShowDeviceSummary();
            if (v) PollDevices(true);
        }));
        c.Add(Switch("Закреплённые заметки в капсуле", S.ShowPinnedNote, v =>
        {
            S.ShowPinnedNote = v;
            RefreshNotes();
            Compact(true);
        }));
        Section("Баннеры событий");
        c.Add(Switch("Смена трека", S.MusicAlerts, v => S.MusicAlerts = v));
        c.Add(Switch("Раскладка, звук, батарея и диски", S.ShowChanges, v => S.ShowChanges = v));
        c.Add(Switch("Завершение загрузок браузера", S.MonitorDownloads, v => { S.MonitorDownloads = v; Watch(); }));
    }
}
