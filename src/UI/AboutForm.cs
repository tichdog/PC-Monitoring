using LiteMonitor.src.Core;
using System;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

namespace LiteMonitor
{
    public class AboutForm : Form
    {
        public AboutForm()
        {


            string strTitle = LanguageManager.T("Menu.About");
            string strDesc = "Лёгкая программа для мониторинга оборудования на рабочем столе.\n© 2025 LiteMonitor Project · Форк tichdog/LiteMonitorRu";
            string strWebPrefix = "GitHub";
            string strClose = LanguageManager.T("Menu.OK");
            string strBug = LanguageManager.T("Menu.Feedback");


            Text = strTitle;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            TopMost = true;


            UIUtils.ScaleFactor = this.DeviceDpi / 96f;
            ClientSize = UIUtils.S(new Size(360, 280));

            var theme = ThemeManager.Current;
            BackColor = ThemeManager.ParseColor(theme.Color.Background);


            var lblTitle = new Label
            {
                Text = "⚡️LiteMonitor",
                Font = new Font(theme.Font.Family, 14, FontStyle.Bold),
                ForeColor = ThemeManager.ParseColor(theme.Color.TextTitle),
                AutoSize = true,
                Location = new Point(UIUtils.S(22), UIUtils.S(28))
            };


            string version = Assembly.GetExecutingAssembly()
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
                .InformationalVersion ?? "1.0.2";


            int plus = version.IndexOf('+');
            if (plus > 0) version = version[..plus];

            var lblVer = new Label
            {
                Text = $"Version {version}",
                ForeColor = ThemeManager.ParseColor(theme.Color.TextPrimary),
                Location = new Point(UIUtils.S(32), UIUtils.S(68)),
                AutoSize = true
            };


            var lblDesc = new Label
            {
                Text = strDesc,
                ForeColor = ThemeManager.ParseColor(theme.Color.TextPrimary),
                Location = new Point(UIUtils.S(32), UIUtils.S(98)),
                AutoSize = true
            };


            var websiteLink = new LinkLabel
            {
                Text = $"{strWebPrefix}: github.com/tichdog/LiteMonitorRu",
                LinkColor = Color.SkyBlue,
                ActiveLinkColor = Color.LightSkyBlue,
                VisitedLinkColor = Color.DeepSkyBlue,
                Location = new Point(UIUtils.S(32), UIUtils.S(150)),
                AutoSize = true
            };
            websiteLink.LinkClicked += (_, __) =>
            {
                try
                {
                    Process.Start(new ProcessStartInfo("https://github.com/tichdog/LiteMonitorRu")
                    { UseShellExecute = true });
                }
                catch { }
            };


            var githubLink = new LinkLabel
            {
                Text = "Issues: github.com/tichdog/LiteMonitorRu/issues",
                LinkColor = Color.SkyBlue,
                ActiveLinkColor = Color.LightSkyBlue,
                VisitedLinkColor = Color.DeepSkyBlue,
                Location = new Point(UIUtils.S(32), UIUtils.S(175)),
                AutoSize = true
            };
            githubLink.LinkClicked += (_, __) =>
            {
                try
                {
                    Process.Start(new ProcessStartInfo("https://github.com/tichdog/LiteMonitorRu")
                    { UseShellExecute = true });
                }
                catch { }
            };


            var btnBug = new Button
            {
                Text = strBug,
                Size = UIUtils.S(new Size(100, 30)),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,

                Location = new Point(UIUtils.S(32), UIUtils.S(235)),
                FlatStyle = FlatStyle.Flat,
                BackColor = ThemeManager.ParseColor(theme.Color.GroupBackground),
                ForeColor = ThemeManager.ParseColor(theme.Color.TextPrimary),
                Font = new Font(theme.Font.Family, 9.5f, FontStyle.Regular)
            };
            btnBug.FlatAppearance.BorderSize = 0;
            btnBug.FlatAppearance.MouseOverBackColor = ThemeManager.ParseColor(theme.Color.BarBackground);
            btnBug.Click += (_, __) =>
            {
                try
                {
                    Process.Start(new ProcessStartInfo("https://github.com/tichdog/LiteMonitorRu/issues")
                    { UseShellExecute = true });
                }
                catch { }
            };


            var btnClose = new Button
            {
                Text = strClose,
                DialogResult = DialogResult.OK,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
                Size = UIUtils.S(new Size(70, 30)),
                Location = new Point(UIUtils.S(270), UIUtils.S(235)),
                FlatStyle = FlatStyle.Flat,
                BackColor = ThemeManager.ParseColor(theme.Color.GroupBackground),
                ForeColor = ThemeManager.ParseColor(theme.Color.TextPrimary),
                Font = new Font(theme.Font.Family, 9.5f, FontStyle.Regular)
            };
            btnClose.FlatAppearance.BorderSize = 0;
            btnClose.FlatAppearance.MouseOverBackColor = ThemeManager.ParseColor(theme.Color.BarBackground);


            Controls.AddRange([lblTitle, lblVer, lblDesc, websiteLink, githubLink, btnBug, btnClose]);
        }
    }
}