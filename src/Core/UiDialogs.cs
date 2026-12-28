using System;
using System.Threading.Tasks;

namespace PCMonitoring
{
    public class DownloadContext
    {
        public string Title { get; set; } = "";
        public string Description { get; set; } = "";
        public string[] Urls { get; set; } = Array.Empty<string>();
        public string SavePath { get; set; } = "";
        public string VersionLabel { get; set; } = "";
    }
}

namespace PCMonitoring.src.Core
{
    public enum UiMessageKind
    {
        Info,
        Warning,
        Error,
        Question
    }

    /// <summary>
    /// UI abstraction so hardware/installer services do not depend on WinForms dialogs.
    /// Handlers are installed by the WPF application on startup.
    /// </summary>
    public static class UiDialogs
    {
        public static Action<string, string, UiMessageKind>? ShowMessageHandler { get; set; }
        public static Func<string, string, bool>? ConfirmHandler { get; set; }
        public static Func<DownloadContext, Settings, bool>? ShowDownloadHandler { get; set; }

        public static void ShowMessage(string text, string title, UiMessageKind kind = UiMessageKind.Info)
        {
            ShowMessageHandler?.Invoke(text, title, kind);
        }

        public static bool Confirm(string text, string title)
        {
            return ConfirmHandler?.Invoke(text, title) ?? false;
        }

        public static bool ShowDownload(DownloadContext context, Settings settings)
        {
            return ShowDownloadHandler?.Invoke(context, settings) ?? false;
        }
    }
}
