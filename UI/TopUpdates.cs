using DynamicIsland.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    readonly UpdateService updater = new();
    readonly DispatcherTimer updateTimer = Every(30_000);

    void StartUpdates()
    {
        if (!UpdateService.Installed) return;
        updateTimer.Tick += async (_, _) =>
        {
            updateTimer.Interval = TimeSpan.FromDays(1);
            if (!S.AutoUpdate || closed || updater.Busy) return;
            await updater.Check(automatic: true);
            if (!closed && S.AutoUpdate && updater.Prepared)
                Toast("Обновление", "Новая версия готова", updater.Review
                    ? "Посмотри условия в разделе «Обновления»" : "Установится при следующем запуске", "\uE895");
        };
        if (S.AutoUpdate) updateTimer.Start();
    }

    void BuildUpdates(StackPanel panel)
    {
        bool installed = App.Checking || UpdateService.Installed;
        panel.Children.Add(Pair(T("Обновления", 17, true), T("Версия " + UpdateService.Current, 12, false, Gray)));
        if (installed)
        {
            panel.Children.Add(Switch("Обновлять автоматически", S.AutoUpdate, value =>
            {
                S.AutoUpdate = value;
                if (!value) { updateTimer.Stop(); updater.Cancel(); }
                else if (!App.Checking) { updateTimer.Interval = TimeSpan.FromSeconds(2); updateTimer.Start(); }
            }));
        }
        var status = T(updater.Status, 12, true, Mint);
        panel.Children.Add(Box(status, 36));
        var action = Primary("Проверить обновления", async () =>
        {
            if (App.Checking || updater.Busy) return;
            Pin(true);
            if (updater.Prepared) updater.InstallNow();
            else await updater.Check(automatic: false);
            if (!closed && tab == 22) UpdatePage();
        }, 242);
        panel.Children.Add(Row(action));
        var hint = T("", 12, false, Gray);
        hint.TextWrapping = TextWrapping.Wrap;
        hint.Margin = new Thickness(6, 8, 6, 0);
        panel.Children.Add(hint);
        refresh = () =>
        {
            status.Text = updater.Status;
            action.IsEnabled = !updater.Busy;
            action.Content = updater.Busy ? "Проверяю…" : !updater.Prepared ? "Проверить обновления" :
                updater.Review ? "Открыть установщик" : "Обновить и перезапустить";
            hint.Text = !installed ? "Установи приложение через мастер установки, чтобы включить автообновление." :
                updater.Prepared && updater.Review ? "Условия изменились. Прочитай их в установщике перед обновлением." :
                S.AutoUpdate ? "Проверяю GitHub при запуске и раз в сутки. Новая версия установится при следующем запуске. Заметки сохранятся." :
                "Автоматические проверка и установка отключены. Обновиться можно вручную.";
        };
    }
}
