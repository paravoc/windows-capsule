using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using DynamicIsland.Core;
using QRCoder;
using static System.Windows.Visibility;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    TelegramDirect? telegramDirect;
    uint directNoticeId = 0x80000000;

    void InitTelegramDirect()
    {
        if (App.Checking) return;
        var direct = telegramDirect = new(Dispatcher);
        direct.UpdateSelection(S.TelegramSelected ??= new());
        direct.Received += notice =>
        {
            if (!closed && S.TelegramDirect)
                ShowTelegramNotice(++directNoticeId, notice.Chat, notice.Text, notice.Created, redacted: false);
        };
        direct.LoggedOut += () =>
        {
            S.TelegramDirect = false;
            S.TelegramSelected.Clear();
            direct.UpdateSelection(S.TelegramSelected);
            ForgetTelegram();
            Change();
        };
        if (S.TelegramDirect && direct.Saved) Loaded += (_, _) => direct.Start();
    }

    void UseDirectTelegram()
    {
        S.TelegramDirect = true;
        lastTelegramNotice = null;
        ForgetTelegram();
        Change();
        Page(26);
    }

    void BuildTelegramDirect(StackPanel panel)
    {
        panel.Children.Add(TelegramHeading("Прямое подключение", Icon("\uE72B", "Назад", () => Page(25), 30, 14)));
        if (telegramDirect is not { } direct)
        {
            panel.Children.Add(TelegramHint("Подключение доступно после обычного запуска приложения."));
            return;
        }
        var state = direct.State;
        var link = direct.QrLink;
        if (state == TelegramDirect.Stage.Ready)
        {
            BuildTelegramChatPicker(panel, direct);
            return;
        }

        if (direct.Status.Length != 0) panel.Children.Add(TelegramHint(direct.Status));

        switch (state)
        {
            case TelegramDirect.Stage.Off:
            case TelegramDirect.Stage.Error:
                if (direct.Saved)
                {
                    panel.Children.Add(Row(Primary("Подключить Telegram", () =>
                    {
                        if (direct.Start()) UseDirectTelegram();
                        else Page(26);
                    }, 216)));
                    panel.Children.Add(TelegramHint("Вход в эту сессию сохраняется на компьютере."));
                }
                if (!direct.Saved || state == TelegramDirect.Stage.Error)
                {
                    var id = Entry("", "API ID, полученный в Telegram");
                    id.MaxLength = 10;
                    var hash = new PasswordBox { MaxLength = 32, VerticalContentAlignment = VerticalAlignment.Center };
                    panel.Children.Add(TelegramHint("API ID"));
                    panel.Children.Add(Box(id, 32));
                    panel.Children.Add(TelegramHint("API hash"));
                    panel.Children.Add(Box(hash, 32));
                    var start = B("Продолжить по QR", () =>
                    {
                        var apiId = id.Text.Trim();
                        var apiHash = hash.Password.Trim();
                        if (!TelegramDirect.ValidCredentials(apiId, apiHash)) return;
                        hash.Clear();
                        if (direct.Start(apiId, apiHash)) UseDirectTelegram();
                        else Page(26);
                    }, 178);
                    start.IsEnabled = false;
                    void Validate() => start.IsEnabled = TelegramDirect.ValidCredentials(id.Text.Trim(), hash.Password.Trim());
                    id.TextChanged += (_, _) => Validate();
                    hash.PasswordChanged += (_, _) => Validate();
                    panel.Children.Add(Row(start, B("Получить API ID", () => Launch("https://my.telegram.org/apps"), 136)));
                    panel.Children.Add(TelegramHint("Введи данные с my.telegram.org в это окно. Затем подтверди новый вход в Telegram."));
                }
                break;
            case TelegramDirect.Stage.Qr:
                if (link != null)
                {
                    using var data = QRCodeGenerator.GenerateQrCode(link, QRCodeGenerator.ECCLevel.M);
                    using var code = new PngByteQRCode(data);
                    using var stream = new MemoryStream(code.GetGraphic(5));
                    var bitmap = new BitmapImage();
                    bitmap.BeginInit();
                    bitmap.CacheOption = BitmapCacheOption.OnLoad;
                    bitmap.StreamSource = stream;
                    bitmap.EndInit();
                    bitmap.Freeze();
                    panel.Children.Add(new Image
                    {
                        Source = bitmap, Height = 146, Width = 146, HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(0, 3, 0, 5)
                    });
                }
                panel.Children.Add(Row(B("Отменить", () => { direct.Stop(); Page(26); }, 128)));
                break;
            case TelegramDirect.Stage.WaitingForQr:
                panel.Children.Add(Row(B("Повторить запрос QR", direct.RetryQr, 176),
                    B("Отменить", () => { direct.Stop(); Page(26); }, 108)));
                break;
            case TelegramDirect.Stage.Password:
                var password = new PasswordBox { VerticalContentAlignment = VerticalAlignment.Center };
                panel.Children.Add(Box(password, 36));
                panel.Children.Add(Row(Primary("Продолжить", () =>
                {
                    var value = password.Password;
                    password.Clear();
                    direct.EnterPassword(value);
                    Page(26);
                }, 151), B("Отменить", () => { direct.Stop(); Page(26); }, 128)));
                break;
        }
        if (S.TelegramDirect && state is TelegramDirect.Stage.Off or TelegramDirect.Stage.Error)
            panel.Children.Add(Row(B("Вернуться к уведомлениям Windows", UseWindowsTelegram, 245)));
        refresh = () =>
        {
            if (state != direct.State || !string.Equals(link, direct.QrLink, StringComparison.Ordinal)) Page(26);
        };
    }

    void UseWindowsTelegram()
    {
        S.TelegramDirect = false;
        telegramDirect?.Stop();
        ForgetTelegram();
        Change();
        Page(25);
    }

    void BuildTelegramChatPicker(StackPanel panel, TelegramDirect direct)
    {
        var count = T("", 11.5, false, TelegramBlue);
        count.Margin = new Thickness(7, 0, 7, 0);
        panel.Children.Add(count);
        var search = Entry("", "Название чата или канала");
        System.Windows.Automation.AutomationProperties.SetName(search, "Поиск чата или канала");
        panel.Children.Add(Box(search, 33));
        panel.Children.Add(Row(B("Загрузить ещё", direct.MoreChats, 155),
            B("Выйти из этой сессии", () => { direct.Stop(logout: true); Page(26); }, 155)));
        var list = new StackPanel();
        panel.Children.Add(list);
        panel.Children.Add(TelegramHint("Баннеры приходят только из отмеченных чатов, даже когда они заглушены в Telegram."));
        var previous = Array.Empty<DirectTelegramChat>();

        void Draw(DirectTelegramChat[] chats)
        {
            previous = chats;
            list.Children.Clear();
            count.Text = $"Выбрано {S.TelegramSelected.Count} из {chats.Length} загруженных чатов";
            string query = search.Text.Trim();
            foreach (var chat in chats.Where(c => c.Title.Contains(query, StringComparison.CurrentCultureIgnoreCase))
                .OrderByDescending(chat => S.TelegramSelected.Contains(chat.Id)).Take(100))
            {
                var cell = new CheckBox
                {
                    Content = T(chat.Title, 13, true), ToolTip = chat.Title + " · " + chat.Kind,
                    IsChecked = S.TelegramSelected.Contains(chat.Id), VerticalContentAlignment = VerticalAlignment.Center
                };
                cell.Click += (_, _) =>
                {
                    if (cell.IsChecked == true) S.TelegramSelected.Add(chat.Id);
                    else
                    {
                        S.TelegramSelected.Remove(chat.Id);
                        ForgetTelegram();
                    }
                    direct.UpdateSelection(S.TelegramSelected);
                    count.Text = $"Выбрано {S.TelegramSelected.Count} из {previous.Length} загруженных чатов";
                    Change();
                };
                list.Children.Add(Box(Pair(cell, T(chat.Kind, 10.5, false, Gray)), 32));
            }
            if (list.Children.Count == 0) list.Children.Add(TelegramHint("Совпадений пока нет."));
        }

        search.TextChanged += (_, _) => Draw(direct.Chats());
        Draw(direct.Chats());
        refresh = () =>
        {
            if (direct.State != TelegramDirect.Stage.Ready) { Page(26); return; }
            var chats = direct.Chats();
            if (!chats.SequenceEqual(previous)) Draw(chats);
        };
    }
}
