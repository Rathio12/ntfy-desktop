using System.Drawing.Drawing2D;
using Microsoft.Win32;
using NtfyTray.Core;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace NtfyTray;

/// <summary>Native Windows notifications for an app that has no installer package.</summary>
sealed class Notifier
{
    const string AppId = "ntfy-desktop";

    readonly Queue<ToastNotification> alive = new();
    readonly SynchronizationContext ui = SynchronizationContext.Current!;

    public event Action? Clicked;

    public Notifier()
    {
        // Windows needs a name and icon registered for the id that sends the notification.
        Directory.CreateDirectory(Store.Folder);
        var icon = Path.Combine(Store.Folder, "logo.png");
        if (!File.Exists(icon))
        {
            using var bitmap = Draw(128, unread: false);
            bitmap.Save(icon);
        }
        using var key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\AppUserModelId\{AppId}");
        key.SetValue("DisplayName", "ntfy-desktop");
        key.SetValue("IconUri", icon);
    }

    public void Show(NtfyMessage message)
    {
        try
        {
            var xml = new XmlDocument();
            xml.LoadXml(Toast.Build(message));
            var toast = new ToastNotification(xml) { SuppressPopup = message.Priority <= 1 };
            toast.Activated += (_, _) => ui.Post(_ => Clicked?.Invoke(), null);

            // Click events are only delivered while the object is still referenced.
            alive.Enqueue(toast);
            if (alive.Count > 50) alive.Dequeue();

            ToastNotificationManager.CreateToastNotifier(AppId).Show(toast);
        }
        catch (Exception e)
        {
            // A popup Windows rejects must not stop message delivery; it is still in the history.
            Program.Log(e);
        }
    }

    public static bool BlockedByWindows
    {
        get
        {
            try { return ToastNotificationManager.CreateToastNotifier(AppId).Setting != NotificationSetting.Enabled; }
            catch (Exception) { return false; } // Unknown until the first notification has been sent.
        }
    }

    /// <summary>ntfy's logo at the given size, with a red dot when something is unread.</summary>
    public static Bitmap Draw(int size, bool unread)
    {
        using var stream = typeof(Notifier).Assembly.GetManifestResourceStream("logo.png")!;
        using var logo = Image.FromStream(stream);
        var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(logo, 0, 0, size, size);
        if (unread)
        {
            g.ScaleTransform(size / 32f, size / 32f);
            g.FillEllipse(Brushes.White, 18, 0, 14, 14);
            g.FillEllipse(Brushes.Red, 20, 2, 10, 10);
        }
        return bitmap;
    }
}
