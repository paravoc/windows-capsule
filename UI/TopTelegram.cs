using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicIsland.Core;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    static readonly SolidColorBrush TelegramBlue = Paint("#53C3FF");
    readonly TelegramInbox telegram = new();
    StackPanel? telegramList;
    bool connectingNotifications;
    DateTimeOffset telegramReminderAt;
    DateTimeOffset? lastTelegramNotice;
    bool TelegramEnabled => S.TelegramAlerts || S.TelegramDirect;
    static readonly TimeSpan TelegramReminderInterval = TimeSpan.FromMinutes(5);

    Button TelegramButton()
    {
        var b = B("Telegram", OpenTelegram, 157);
        b.Foreground = TelegramBlue;
        return b;
    }

    void ClearTelegramBanners()
    {
        waitingBanners.RemoveAll(item => item.TelegramId.HasValue || item.TelegramSummary);
        if (currentBanner is { TelegramSummary: true } || currentBanner?.TelegramId.HasValue == true) ClearToast();
    }

    void ForgetTelegram()
    {
        telegram.Clear();
        ClearTelegramBanners();
        if (tab == 23) FillTelegram();
        Compact();
    }

    void ReceiveNotification(ToastInfo notification)
    {
        if (closed) return;
        if (!notification.Telegram)
        {
            Toast(notification.App, notification.Title, notification.Body, "\uEA8F");
            return;
        }
        if (!S.TelegramAlerts || S.TelegramDirect) return;
        ShowTelegramNotice(notification.NotificationId, notification.Title, notification.Body, notification.Created, notification.Redacted);
    }

    void ShowTelegramNotice(uint id, string title, string body, DateTimeOffset created, bool redacted)
    {
        lastTelegramNotice = DateTimeOffset.Now;
        if (telegram.Unseen == 0) telegramReminderAt = DateTimeOffset.Now + TelegramReminderInterval;
        bool masked = redacted || S.TelegramPrivate || (S.ShowNotifications && S.Private);
        telegram.Add(new TelegramItem(id, title, body, created, masked));
        var item = telegram.Items.FirstOrDefault(x => x.Id == id);
        if (item == null) return;
        if (form == Form.Open && tab == 23)
        {
            FillTelegram();
            return;
        }
        waitingBanners.RemoveAll(b => b.TelegramId == item.Id);
        if (currentBanner?.TelegramId == item.Id) RemoveBanner();
        Toast("Telegram", masked ? "Новое сообщение" : item.Title, masked ? "Текст скрыт" : item.Body,
            "\uE724", 4900, telegramId: item.Id);
        if (S.TelegramSound && !hidden && !Miniature) PlaySoftSound();
        Compact();
    }

    void RemindTelegram(DateTimeOffset now)
    {
        int unread = telegram.Unseen;
        if (!TelegramEnabled || !S.TelegramRemind || unread == 0 || hidden || Miniature || Quiet ||
            currentBanner != null || now < telegramReminderAt) return;
        telegramReminderAt = now + TelegramReminderInterval;
        Toast("Telegram", $"Непросмотренные сообщения · {unread}", "", "\uE724", 3800, telegramSummary: true);
        if (S.TelegramSound) PlaySoftSound();
    }

    void ClearSeenTelegram()
    {
        telegram.RemoveSeen();
        waitingBanners.RemoveAll(b => b.TelegramId is { } id && telegram.Items.All(item => item.Id != id) ||
            b.TelegramSummary && telegram.Unseen == 0);
    }

    void OpenTelegram()
    {
        ClearTelegramBanners();
        Expand(true, 23);
    }

    static Brush TelegramAvatar(TelegramItem item)
    {
        string[] colors = ["#207CB2", "#2B68B3", "#674DB5", "#207C79", "#A1497C", "#A05156"];
        int index = item.Redacted ? 0 : (int)(item.Id % (uint)colors.Length);
        var brush = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(colors[index]),
            Color.FromRgb(22, 33, 54), 65);
        brush.Freeze();
        return brush;
    }

    static TextBlock TelegramHint(string text)
    {
        var line = T(text, 11.5, false, Gray);
        line.TextWrapping = TextWrapping.Wrap;
        line.Margin = new Thickness(6, 5, 6, 4);
        return line;
    }

    Grid TelegramHeading(string label, Button end)
    {
        var symbol = T("\uE724", 15, false, TelegramBlue);
        symbol.FontFamily = Symbols;
        symbol.Margin = new Thickness(0, 0, 8, 0);
        var heading = Row(symbol, T(label, 17, true));
        heading.HorizontalAlignment = HorizontalAlignment.Left;
        var line = Pair(heading, end);
        line.Margin = new Thickness(5, 0, 5, 4);
        line.Height = 31;
        return line;
    }

    void BuildTelegram(StackPanel panel)
    {
        panel.Children.Add(TelegramHeading("Telegram", Icon("\uE713", "Настройки Telegram", () => Page(25), 30, 14)));
        panel.Children.Add(Row(B(S.TelegramDirect ? "Выбрать чаты" : "Подключить напрямую", () => Page(26), 141),
            B("Открыть Telegram", () => Launch("tg://"), 124), B("Очистить", ForgetTelegram, 78)));
        telegramList = new StackPanel { Margin = new Thickness(4, 5, 4, 0) };
        panel.Children.Add(telegramList);
        FillTelegram();
    }

    void FillTelegram()
    {
        if (telegramList is not { } list) return;
        telegram.MarkSeen();
        list.Children.Clear();
        if (telegram.Items.Count == 0)
        {
            if (S.TelegramDirect)
                list.Children.Add(TelegramHint("Здесь появятся новые сообщения из выбранных чатов."));
            else if (!S.TelegramAlerts)
            {
                list.Children.Add(TelegramHint("Подключи уведомления Windows, чтобы видеть здесь новые сообщения."));
                var connect = Primary("Подключить уведомления", () => Page(25), 204);
                connect.Background = TelegramBlue;
                list.Children.Add(Row(connect));
            }
            else list.Children.Add(TelegramHint(App.Checking || App.Notifications.Available
                ? (lastTelegramNotice.HasValue ? "Новых сообщений на островке пока нет." :
                    "Жду уведомление Telegram в Центре уведомлений Windows.")
                : "Windows отключила доступ. Проверь разрешение в настройках."));
            return;
        }
        foreach (var item in telegram.Items)
        {
            var avatar = new Border
            {
                Width = 36, Height = 36, CornerRadius = new CornerRadius(18),
                Background = TelegramAvatar(item), Child = T(item.Initials, 12, true)
            };
            ((TextBlock)avatar.Child).HorizontalAlignment = HorizontalAlignment.Center;
            var text = new StackPanel { Margin = new Thickness(9, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
            var time = T(item.Created.ToLocalTime().ToString("HH:mm"), 10.5, false, Gray);
            text.Children.Add(Pair(T(item.Title, 13, true), time));
            text.Children.Add(T(item.Body, 11.5, false, Gray));
            var details = new DockPanel();
            DockPanel.SetDock(avatar, Dock.Left);
            details.Children.Add(avatar);
            details.Children.Add(text);
            var card = Box(details, 48, 8);
            card.Background = Paint("#172029");
            var close = Icon("\uE711", "Убрать из списка островка", () => { telegram.Remove(item.Id); FillTelegram(); }, 25, 10);
            list.Children.Add(Pair(card, close));
        }
    }

    async void ConnectTelegram(bool enabled)
    {
        if (App.Checking || connectingNotifications) return;
        connectingNotifications = true;
        try
        {
            Pin(true);
            S.TelegramAlerts = enabled;
            if (enabled)
            {
                await App.Notifications.InitAsync(requestAccess: true);
                if (closed) return;
                S.TelegramAlerts = App.Notifications.Available;
            }
            if (!S.TelegramAlerts)
            {
                if (!S.ShowNotifications) App.Notifications.Dispose();
                ForgetTelegram();
            }
            Change();
            if (tab == 25 && form == Form.Open) Page(25);
        }
        finally { connectingNotifications = false; }
    }

    void BuildTelegramSettings(StackPanel panel)
    {
        panel.Children.Add(TelegramHeading("Уведомления Telegram", Icon("\uE72B", "Назад", OpenTelegram, 30, 14)));
        var delivery = TelegramHint("");
        panel.Children.Add(delivery);
        panel.Children.Add(Row(B("Подключение и выбор чатов", () => Page(26), 240)));
        if (!S.TelegramDirect)
            panel.Children.Add(Switch("Баннеры из Windows", S.TelegramAlerts, ConnectTelegram));
        panel.Children.Add(Switch("Звук сообщений", S.TelegramSound, value => S.TelegramSound = value));
        panel.Children.Add(Switch("Напоминать раз в 5 минут", S.TelegramRemind, value =>
        {
            S.TelegramRemind = value;
            telegramReminderAt = DateTimeOffset.Now + TelegramReminderInterval;
        }));
        panel.Children.Add(Switch("Скрывать имена и текст", S.TelegramPrivate, value =>
        {
            S.TelegramPrivate = value;
            ForgetTelegram();
        }));
        if (S.ShowNotifications && S.Private)
            panel.Children.Add(TelegramHint("Общая настройка приватности Windows тоже скрывает имена и текст на островке."));
        panel.Children.Add(TelegramHint("Просмотренные карточки исчезают после закрытия панели."));
        panel.Children.Add(Row(B("Разрешения Windows", () => Launch("ms-settings:notifications")), B("Telegram", () => Launch("tg://"), 112)));
        refresh = () => delivery.Text = S.TelegramDirect ? "Используется прямое подключение. Баннеры Windows для Telegram пропускаются."
            : !S.TelegramAlerts ? "Приём уведомлений выключен."
            : !App.Checking && !App.Notifications.Available ? "Windows не дала доступ к уведомлениям."
            : lastTelegramNotice is { } time ? $"Последнее уведомление Windows в {time:HH:mm}."
            : "Доступ Windows есть. После запуска уведомлений Telegram ещё не было.";
    }
}
