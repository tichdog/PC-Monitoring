using LiteMonitor.src.Core;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LiteMonitor
{
    public static class UIRenderer
    {

        // private static readonly Dictionary<string, SolidBrush> _brushCache = new();
        // private static SolidBrush GetBrush(string color, Theme t) { ... }


        public static void ClearCache()
        {

            UIUtils.ClearBrushCache();
        }

        public static void Render(Graphics g, List<GroupLayoutInfo> groups, Theme t)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;





            g.FillRectangle(UIUtils.GetBrush(t.Color.Background),
                new Rectangle(-5, -5, (int)g.VisibleClipBounds.Width + 10, (int)g.VisibleClipBounds.Height + 10));


            DrawMainTitle(g, t);


            foreach (var gr in groups)
            {
                DrawGroupBackground(g, gr, t);


                for (int i = 0; i < gr.Items.Count; i++)
                {
                    var it = gr.Items[i];
                    bool isLast = (i == gr.Items.Count - 1);

                    if (it.Style == MetricRenderStyle.TwoColumn)
                        DrawTwoColumnItem(g, it, t);
                    else if (it.Style == MetricRenderStyle.TextOnly)
                        DrawTextItem(g, it, t, isLast);
                    else
                        DrawStandardItem(g, it, t);
                }
            }
        }

        public static Rectangle GetMainTitleRect(Theme t)
        {
            int titleH = t.FontTitle.Height;
            int titlePadding = (int)(4 * t.Layout.LayoutScale);
            return new Rectangle(t.Layout.Padding, t.Layout.Padding, t.Layout.Width - t.Layout.Padding * 2, titleH + titlePadding);
        }

        public static Rectangle GetGroupTitleRect(GroupLayoutInfo gr, Theme t)
        {
            int gp = t.Layout.GroupPadding;
            int titleH = t.FontGroup.Height;
            int titleY = gr.Bounds.Y - t.Layout.GroupTitleOffset - titleH;
            int extraH = (int)(8 * t.Layout.LayoutScale);
            return new Rectangle(gr.Bounds.X + gp, System.Math.Max(0, titleY - extraH / 2), gr.Bounds.Width - gp * 2, titleH + extraH);
        }

        private static void DrawMainTitle(Graphics g, Theme t)
        {
            if (!Settings.Load().ShowMainTitle) return;
            string title = LanguageManager.T("Title");
            if (string.IsNullOrEmpty(title) || title == "Title") return;
            var titleRect = GetMainTitleRect(t);
            TextRenderer.DrawText(g, title, t.FontTitle, titleRect,
                ThemeManager.ParseColor(t.Color.TextTitle),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        private static void DrawGroupBackground(Graphics g, GroupLayoutInfo gr, Theme t)
        {
            int gp = t.Layout.GroupPadding;
            UIUtils.FillRoundRect(g, gr.Bounds, t.Layout.GroupRadius, ThemeManager.ParseColor(t.Color.GroupBackground));
            if (gr.HideTitle) return;

            string label = string.IsNullOrEmpty(gr.Label) ? gr.GroupName : gr.Label;
            var rectTitle = GetGroupTitleRect(gr, t);

            TextRenderer.DrawText(g, label, t.FontGroup, rectTitle,
                ThemeManager.ParseColor(t.Color.TextGroup),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        /// <summary>

        /// </summary>
        private static void DrawStandardItem(Graphics g, MetricItem it, Theme t)
        {
            if (it.Bounds == Rectangle.Empty) return;



            string label = string.IsNullOrEmpty(it.Label) ? it.Key : it.Label;

            TextRenderer.DrawText(g, label, t.FontItem, it.LabelRect,
                ThemeManager.ParseColor(t.Color.TextPrimary),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);


            string valText = it.GetFormattedText(false);


            Color valColor = it.GetTextColor(t);

            TextRenderer.DrawText(g, valText, t.FontValue, it.ValueRect,
                valColor,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);


            UIUtils.DrawBar(g, it, t);
        }

        /// <summary>

        /// </summary>
        private static void DrawTwoColumnItem(Graphics g, MetricItem it, Theme t)
        {
            if (it.Bounds == Rectangle.Empty) return;


            string label = string.IsNullOrEmpty(it.Label) ? it.Key : it.Label;

            TextRenderer.DrawText(g, label, t.FontItem, it.LabelRect,
                ThemeManager.ParseColor(t.Color.TextPrimary),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.NoPadding);




            bool narrow = t.Layout.Width < 240 * t.Layout.LayoutScale;
            string valText = it.GetFormattedText(narrow);



            Color valColor = it.GetTextColor(t);

            TextRenderer.DrawText(g, valText, t.FontValue, it.ValueRect,
                valColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.Bottom | TextFormatFlags.NoPadding);
        }


        private static void DrawTextItem(Graphics g, MetricItem it, Theme t, bool isLast)
        {
            if (it.Bounds == Rectangle.Empty) return;


            string label = string.IsNullOrEmpty(it.Label) ? it.Key : it.Label;
            TextRenderer.DrawText(g, label, t.FontItem, it.LabelRect,
                ThemeManager.ParseColor(t.Color.TextPrimary),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);




            string text = it.GetFormattedText(false);


            // [Fix] Use GetTextColor(t) to respect Plugin Color Override
            Color valColor = it.GetTextColor(t);
            TextRenderer.DrawText(g, text, t.FontItem, it.ValueRect,
                valColor,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);


            if (!isLast)
            {

                Color divColor = Color.FromArgb(100, ThemeManager.ParseColor(t.Color.BarBackground));


                var pen = UIUtils.GetPen(divColor, 1);


                int lineY = it.Bounds.Bottom - 1;
                g.DrawLine(pen, it.Bounds.Left + 5, lineY, it.Bounds.Right - 5, lineY);
            }
        }

    }
}