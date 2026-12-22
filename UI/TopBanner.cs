using DynamicIsland.Core;
using System.Windows.Media.Imaging;
using System.Windows;
using System.Windows.Media;
using static System.Windows.Visibility;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    enum BannerKind { Transient, Clipboard, SystemAlert, Important }
    sealed record BannerItem(BannerKind Kind, string Name, string Title, string Body,
        string Glyph, int Duration, BitmapSource? Preview = null, string? NoteId = null,
        uint? TelegramId = null, bool TelegramSummary = false);

    const int MaxWaiting = 8;
    readonly List<BannerItem> waitingBanners = new();
    BannerItem? currentBanner;

    void Toast(string name, string title, string body = "", string glyph = "\uE946",
        int ms = 3400, bool important = false, string? noteId = null, uint? telegramId = null, bool telegramSummary = false)
    {
        if (closed || (Quiet && !important)) return;
        bool windows = glyph == "\uEA8F" && !important;
        bool system = windows || telegramId.HasValue || telegramSummary || glyph is "\uE717" or "\uE896";
        if (windows && S.Private)
            (name, title, body) = ("Windows", "Новое уведомление", "Содержимое скрыто");

        var kind = important ? BannerKind.Important :
            system ? BannerKind.SystemAlert : BannerKind.Transient;
        if (kind == BannerKind.Transient && (hidden || Miniature)) return;
        var item = new BannerItem(kind, name, title, body, glyph, ms, NoteId:noteId,
            TelegramId:telegramId, TelegramSummary:telegramSummary);
        if (!system && !important)
        {
            if (currentBanner?.Kind is not (BannerKind.Important or BannerKind.SystemAlert))
                DisplayBanner(item);
            return;
        }

        // A timer may interrupt a message. The message resumes ahead of later messages.
        if (currentBanner is { Kind: BannerKind.SystemAlert } && important)
            PauseBanners();
        else if (currentBanner?.Kind is BannerKind.Transient or BannerKind.Clipboard)
            RemoveBanner();
        QueueBanner(item);
        PumpBanners();
    }

    void QueueBanner(BannerItem item, bool resume = false)
    {
        // Keep FIFO order in each priority class, with important alerts at the front.
        int firstMessage = waitingBanners.FindIndex(b => b.Kind == BannerKind.SystemAlert);
        if (firstMessage < 0) firstMessage = waitingBanners.Count;
        int index = item.Kind == BannerKind.Important
            ? (resume ? 0 : firstMessage)
            : (resume ? firstMessage : waitingBanners.Count);
        waitingBanners.Insert(index, item);
        if (waitingBanners.Count > MaxWaiting)
        {
            int discard = waitingBanners.FindIndex(b => b.Kind == BannerKind.SystemAlert);
            waitingBanners.RemoveAt(discard < 0 ? 0 : discard);
        }
    }

    void ShowClip(ClipboardPreview item)
    {
        if (closed) return;
        if (!S.ShowClipboard || hidden || Quiet || Miniature ||
            (tab == 26 && telegramDirect?.State != TelegramDirect.Stage.Ready))
        {
            ClearClip();
            return;
        }
        // Never put clipboard text or bitmaps in the queue.
        if (currentBanner?.Kind is BannerKind.Important or BannerKind.SystemAlert) return;
        bool mask = S.PrivateClipboard;
        string content = mask && !item.IsImage ? "••••" : item.Text;
        if (item.IsImage) content = content.Replace(" пикс.", "").Replace("  ·  ", " · ");
        DisplayBanner(new BannerItem(BannerKind.Clipboard, "", "", content, "", 2050, mask ? null : item.Image));
    }

    void ClearClip()
    {
        if (currentBanner?.Kind == BannerKind.Clipboard) ClearToast();
    }

    void DisplayBanner(BannerItem item)
    {
        RemoveBanner();
        currentBanner = item;
        if (form == Form.Open)
        {
            bool brief = item.Kind == BannerKind.Clipboard;
            string summary = brief ? item.Body
                : item.Name + "   ·   " + item.Title;
            bool showDetails = !brief && item.Body.Length > 0;
            Inline.HorizontalAlignment = brief ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
            Inline.MaxWidth = brief ? 245 : 400;
            Inline.Height = brief ? 34 : 42;
            InlineImage.Height = brief ? 24 : 34;
            InlineText.Text = summary;
            InlineDetail.Text = showDetails ? item.Body : "";
            InlineDetail.Visibility = showDetails ? Visible : Collapsed;
            InlineImage.Source = item.Preview;
            InlineImage.Visibility = item.Preview == null ? Collapsed : Visible;
            Inline.Visibility = Visible;
        }
        else if (item.Kind == BannerKind.Clipboard)
        {
            PeekText.Text = item.Body;
            PeekTile.Visibility = item.Preview == null ? Collapsed : Visible;
            PeekTile.Background = null;
            double imageWidth = 0;
            if (item.Preview is { } preview)
            {
                PeekTile.Width = Math.Clamp(24d * preview.PixelWidth / Math.Max(1,preview.PixelHeight), 18, 46);
                PeekTile.Background = new ImageBrush(preview) {Stretch=Stretch.UniformToFill};
                imageWidth = PeekTile.Width + 9;
            }
            PeekText.Measure(new Size(double.PositiveInfinity,34));
            double width = Math.Clamp(Math.Ceiling(PeekText.DesiredSize.Width)+30+imageWidth+(PeekDot.Visibility==Visible?12:0),120,232);
            PeekContent.Width=width;
            Shape(Form.Peek,width,34);
        }
        else
        {
            SourceName.Text = item.Name;
            RefreshNoticeSensors();
            Headline.Text = item.Title.Length > 0 ? item.Title : item.Body;
            Detail.Text = item.Title.Length > 0 ? item.Body : "";
            string color = item.Glyph switch
            {
                "\uE916" or "\uE720" or "\uEBA0" => "FFAC42",
                "\uE8D6" => "FF6C99",
                "\uE945" or "\uE896" or "\uE88E" => "54E3A0",
                "\uE717" or "\uE823" => "B599FF",
                "\uE765" or "\uE767" or "\uE7F5" => "62D9FF",
                _ when item.Kind == BannerKind.Important => "FFBD61",
                _ => "69ACFF"
            };
            NoticeBadge.Background = Paint("#33" + color);
            NoticeIcon.Foreground = Paint("#" + color);
            NoticeIcon.Text = item.Glyph;
            NoticeIcon.FontFamily = Symbols;
            NoticeIcon.FontSize = 21;
            NoticeBadge.CornerRadius = new CornerRadius(13);
            if (item.TelegramId is { } id && telegram.Items.FirstOrDefault(x => x.Id == id) is { } message)
            {
                NoticeBadge.Background = TelegramAvatar(message);
                NoticeBadge.CornerRadius = new CornerRadius(24);
                NoticeIcon.FontFamily = message.Redacted ? Symbols : FontFamily;
                NoticeIcon.Text = message.Redacted ? item.Glyph : message.Initials;
                NoticeIcon.FontSize = 17;
                NoticeIcon.Foreground = Brushes.White;
            }
            NoticeIcon.Visibility = item.Preview == null ? Visible : Collapsed;
            NoticeImage.Source = item.Preview;
            NoticeImage.Visibility = item.Preview == null ? Collapsed : Visible;
            Shape(Form.Toast, 360, 76);
        }
        banner.Interval = TimeSpan.FromMilliseconds(item.Duration);
        banner.Start();
    }

    void RefreshNoticeSensors()
    {
        bool telegramBanner = currentBanner is { TelegramSummary: true } || currentBanner?.TelegramId.HasValue == true;
        NoticeMic.Visibility = telegramBanner && status.Mic ? Visible : Collapsed;
        NoticeMic.Foreground = MicTint;
        NoticeCamera.Visibility = telegramBanner && status.Camera ? Visible : Collapsed;
    }

    void RemoveBanner()
    {
        banner.Stop();
        currentBanner = null;
        Inline.Visibility = InlineImage.Visibility = NoticeImage.Visibility = Collapsed;
        InlineImage.Source = NoticeImage.Source = null;
        PeekTile.Background = null; PeekText.Text = "";
        Headline.Text = Detail.Text = InlineText.Text = InlineDetail.Text = SourceName.Text = NoticeIcon.Text = "";
    }

    void PauseBanners()
    {
        if (currentBanner is { Kind: BannerKind.SystemAlert or BannerKind.Important } item)
            QueueBanner(item, resume: true);
        RemoveBanner();
    }

    void PumpBanners()
    {
        if (closed || hidden || Miniature || currentBanner != null) return;
        while (waitingBanners.Count > 0)
        {
            var next = waitingBanners[0];
            waitingBanners.RemoveAt(0);
            if (Quiet && next.Kind != BannerKind.Important) continue;
            DisplayBanner(next);
            return;
        }
        if (form is Form.Toast or Form.Peek) Compact(false, true);
    }

    void ClearToast()
    {
        RemoveBanner();
        PumpBanners();
    }

    void ResetBanners()
    {
        waitingBanners.Clear();
        ClearToast();
    }
}
