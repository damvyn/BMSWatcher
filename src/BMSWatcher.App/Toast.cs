using System.Xml.Linq;
using Microsoft.Win32;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace BMSWatcher.App;

/// <summary>
/// Windows notifications that stay in the notification centre until dismissed.
/// Tray balloons are simpler, but they vanish for good if nobody is looking.
/// </summary>
public static class Toast
{
    private const string AppId = "BMSWatcher";

    /// <summary>Returns false if Windows would not accept the notification.</summary>
    public static bool TryShow(string title, string text)
    {
        try
        {
            // Windows needs to know the app id; installers normally register it, and this app has none.
            using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Classes\AppUserModelId\" + AppId))
                key.SetValue("DisplayName", "BMSWatcher");

            var xml = new XmlDocument();
            xml.LoadXml(new XElement("toast",
                new XElement("visual",
                    new XElement("binding", new XAttribute("template", "ToastGeneric"),
                        new XElement("text", title),
                        new XElement("text", text)))).ToString());
            ToastNotificationManager.CreateToastNotifier(AppId).Show(new ToastNotification(xml));
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
