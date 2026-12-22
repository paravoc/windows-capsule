using DynamicIsland.Core;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    async Task VerifyTelegram(Action<bool, string> check, Action<string> snap)
    {
        S.TelegramAlerts = true;
        S.TelegramPrivate = false;
        S.ShowNotifications = false;
        TelegramInbox inbox = telegram;
        var now = DateTimeOffset.Now;
        check(TelegramDirect.ValidCredentials("100000", new string('a',32)) &&
            !TelegramDirect.ValidCredentials("-1", new string('a',32)), "Telegram API values validated locally");
        long date=now.ToUnixTimeSeconds();
        HashSet<long> chosen=[-10012345L];
        check(TelegramDirect.ShouldNotify(chosen,-10012345L,false,date,now) &&
            !TelegramDirect.ShouldNotify(chosen,-10012346L,false,date,now) &&
            !TelegramDirect.ShouldNotify(chosen,-10012345L,true,date,now) &&
            !TelegramDirect.ShouldNotify(chosen,-10012345L,false,date-10,now), "Only fresh incoming messages from selected Telegram chats are displayed");
        S.TelegramDirect=true;
        S.ShowNotifications=true;
        check(!NotificationService.ShouldNotify(S,"Telegram",true,out _,out _) &&
            NotificationService.ShouldNotify(S,"Windows",false,out _,out _), "Direct mode suppresses duplicate Windows Telegram alerts only");
        S.TelegramDirect=false;
        S.ShowNotifications=false;
        check(TelegramDirect.VerifyNativeJson(), "Native TDLib starts, waits for app credentials and closes without login");
        ApplyCapture(CaptureStatus.Empty with { Mic = true, Microphones = ["Тест микрофона"] });
        ToastInfo Item(uint id, string name, string body) => new()
        {
            App = "Telegram", Telegram = true, NotificationId = id,
            Title = name, Body = body, Created = now.AddSeconds(id)
        };

        check(NotificationService.IsTelegram("Telegram Desktop", "Telegram.TelegramDesktop", ""), "Recognize Telegram Desktop on Windows");
        check(NotificationService.IsTelegram("Telegram", "", "TelegramMessengerLLP.TelegramDesktop_t4vj0pshhgkwm"), "Recognize Telegram from Store");
        check(!NotificationService.IsTelegram("Telegram Desktop", "Another.Publisher", ""), "Reject unrelated app claiming Telegram name");

        ReceiveNotification(Item(1, "Лера Соколова", "Давай в 19:30 у входа"));
        ReceiveNotification(Item(2, "Миша Орлов", "Получилось, спасибо!"));
        await Task.Delay(390);
        check(Notice.IsVisible && currentBanner?.TelegramId == 1 && NoticeIcon.Text == "ЛС" && inbox.Unseen == 2 && NoticeMic.IsVisible,
            "Telegram banner and microphone status coexist");
        snap("telegram-notice");
        ClearToast();
        ClearToast();
        await Task.Delay(390);
        check(Capsule.IsVisible && TelegramChip.IsVisible && TelegramCount.Text == "2" && Mic.IsVisible,
            "Collapsed capsule keeps Telegram unread count beside an active microphone");
        snap("telegram-mic");
        Toast("Telegram", "Лера Соколова", "Давай в 19:30 у входа", "\uE724", telegramId: 1);
        OpenNotice(true);
        await WaitForReveal();
        check(tab == 23 && telegramList?.Children.Count == 2 && inbox.Unseen == 0 && currentBanner == null,
            "The banner opens the Telegram list and dismisses queued previews");
        snap("telegram");
        ClosePanel();
        check(inbox.Items.Count == 0, "Closing Telegram removes viewed items");
        ReceiveNotification(Item(5, "Тестовый канал", "Новость"));
        ClearToast();
        var due = DateTimeOffset.Now + TelegramReminderInterval + TimeSpan.FromSeconds(1);
        RemindTelegram(due);
        check(currentBanner is { TelegramSummary: true } && inbox.Unseen == 1, "Telegram reminds about unviewed notifications");
        OpenNotice(true);
        ClosePanel();
        RemindTelegram(due + TelegramReminderInterval);
        check(inbox.Items.Count == 0 && currentBanner == null, "Viewing and closing stops reminders");
        OpenTelegram();
        S.TelegramPrivate = true;
        ForgetTelegram();
        ReceiveNotification(Item(3, "Private name", "Private message"));
        check(inbox.Items.Count == 1 && inbox.Items[0] is { Redacted: true, Title: "Telegram", Body: "Новое сообщение" }, "Telegram privacy clears old data and masks new messages");
        S.TelegramAlerts = false;
        ForgetTelegram();
        ReceiveNotification(Item(4, "Hidden sender", "Hidden message"));
        check(inbox.Items.Count == 0 && currentBanner == null, "Disabled Telegram ignores incoming messages");
        ClosePanel();
        await Task.Delay(350);
        ApplyCapture(CaptureStatus.Empty);
    }

}
