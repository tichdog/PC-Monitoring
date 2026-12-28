using LiteMonitor.src.Core;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace LiteMonitor
{
    /// <summary>


    /// </summary>
    public class GroupLayoutInfo
    {
        public string GroupName { get; set; }

        public string Label { get; set; } = "";
        public bool HideTitle { get; set; } = false;
        public Rectangle Bounds { get; set; }
        public List<MetricItem> Items { get; set; }

        public GroupLayoutInfo(string name, List<MetricItem> items)
        {
            GroupName = name;
            Items = items;
            Bounds = Rectangle.Empty;
        }
    }

    public class UILayout
    {
        private readonly Theme _t;

        public UILayout(Theme t) { _t = t; }

        /// <summary>

        /// </summary>
        public int Build(List<GroupLayoutInfo> groups)
        {

            float s = _t.Layout.LayoutScale;
            if (s <= 0) s = 1.0f;


            int innerPad = (int)(10 * s);
            int innerPadTotal = innerPad * 2;
            int barMinH = (int)(4 * s);
            int barBotGap = (int)(3 * s);



            int x = _t.Layout.Padding - 1;

            int y = _t.Layout.Padding;
            int w = _t.Layout.Width - _t.Layout.Padding * 2;
            int rowH = _t.Layout.RowHeight;


            string title = LanguageManager.T("Title");
            if (Settings.Load().ShowMainTitle && !string.IsNullOrEmpty(title) && title != "Title")
                y += rowH + _t.Layout.Padding;


            // ==========================================================================================
            // if (Dashboard == null) Dashboard = new DashboardInfo(); ...


            for (int idx = 0; idx < groups.Count; idx++)
            {
                var g = groups[idx];


                bool isDashboard = g.GroupName.Equals("DASH", StringComparison.OrdinalIgnoreCase);

                bool isTwoColumnGroup =
                    g.GroupName.Equals("NET", StringComparison.OrdinalIgnoreCase) ||
                    g.GroupName.Equals("DISK", StringComparison.OrdinalIgnoreCase) ||
                    g.GroupName.Equals("DATA", StringComparison.OrdinalIgnoreCase);

                int contentHeight;


                int groupPadding = _t.Layout.GroupPadding;
                if (isDashboard)
                {
                    groupPadding = Math.Max(2, groupPadding / 2);
                }


                int itemY = y + groupPadding;


                if (isTwoColumnGroup)
                {
                    itemY += _t.Layout.ItemGap / 2;
                }

                int startItemY = itemY;


                // -------------------------------------------------------------
                List<MetricItem> buffer2Col = new List<MetricItem>();
                int listRowH = (int)(rowH * 0.8);


                void FlushBuffer()
                {
                    if (buffer2Col.Count == 0) return;


                    int twoLineH = rowH;
                    int colWidth = w / 2;


                    for (int i = 0; i < buffer2Col.Count; i++)
                    {
                        var it = buffer2Col[i];
                        it.Style = MetricRenderStyle.TwoColumn;


                        int itemX = (i == 0) ? x : x + colWidth;


                        it.Bounds = new Rectangle(itemX, itemY, colWidth, twoLineH);


                        int halfH = twoLineH / 2;
                        it.LabelRect = new Rectangle(itemX, itemY, colWidth, halfH);
                        it.ValueRect = new Rectangle(itemX, itemY + halfH, colWidth, twoLineH - halfH);
                    }


                    itemY += twoLineH + _t.Layout.ItemGap;
                    buffer2Col.Clear();
                }

                foreach (var it in g.Items)
                {

                    if (isDashboard)
                    {
                        FlushBuffer();

                        it.Style = MetricRenderStyle.TextOnly;
                        it.Bounds = new Rectangle(x, itemY, w, listRowH);
                        var inner = new Rectangle(x + innerPad, itemY, w - innerPadTotal, listRowH);
                        it.LabelRect = inner;
                        it.ValueRect = inner;

                        itemY += listRowH;
                    }

                    else if (isTwoColumnGroup)
                    {
                        buffer2Col.Add(it);
                        if (buffer2Col.Count >= 2) FlushBuffer();
                    }

                    else
                    {
                        FlushBuffer();

                        it.Style = MetricRenderStyle.StandardBar;
                        it.Bounds = new Rectangle(x, itemY, w, rowH);
                        var inner = new Rectangle(x + innerPad, itemY, w - innerPadTotal, rowH);

                        int topH = (int)(inner.Height * 0.60);
                        var topRect = new Rectangle(inner.X, inner.Y, inner.Width, topH);
                        it.LabelRect = topRect;
                        it.ValueRect = topRect;

                        int barH = Math.Max(barMinH, (int)(inner.Height * 0.23));
                        int barY = inner.Bottom - barH - barBotGap;
                        it.BarRect = new Rectangle(inner.X, barY, inner.Width, barH);

                        itemY += rowH + _t.Layout.ItemGap;
                    }
                }
                FlushBuffer();


                contentHeight = itemY - startItemY;




                if (!isDashboard && !isTwoColumnGroup && contentHeight > 0)
                {
                    contentHeight -= _t.Layout.ItemGap;
                }


                int groupHeight = groupPadding * 2 + contentHeight;
                g.Bounds = new Rectangle(x, y, w, groupHeight);


                if (idx < groups.Count - 1)
                    y += groupHeight + _t.Layout.GroupSpacing + _t.Layout.GroupBottom;
                else
                    y += groupHeight;
            }

            return y + _t.Layout.Padding;
        }
    }
}