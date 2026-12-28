using LiteMonitor.src.Core;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace LiteMonitor
{
    public enum LayoutMode
    {
        Horizontal,
        Taskbar
    }

    public class HorizontalLayout
    {
        private readonly Theme _t;
        private readonly LayoutMode _mode;
        private readonly Settings _settings;

        private readonly int _padding;
        private int _rowH;

        // DPI
        private readonly float _dpiScale;

        public int PanelWidth { get; private set; }

        public HorizontalLayout(Theme t, int initialWidth, LayoutMode mode, Settings? settings = null)
        {
            _t = t;
            _mode = mode;
            _settings = settings ?? Settings.Load();

            using (var g = Graphics.FromHwnd(IntPtr.Zero))
            {
                _dpiScale = g.DpiX / 96f;
            }

            _padding = t.Layout.Padding;

            if (mode == LayoutMode.Horizontal)
                _rowH = Math.Max(t.FontItem.Height, t.FontValue.Height);
            else
                _rowH = 0;

            PanelWidth = initialWidth;
        }

        /// <summary>

        /// </summary>
        public int Build(List<Column> cols, int taskbarHeight = 32)
        {
            if (cols == null || cols.Count == 0) return 0;

            var s = _settings.GetStyle();
            int pad = _padding;
            int padV = _padding / 2;
            bool isTaskbarSingle = (_mode == LayoutMode.Taskbar && _settings.TaskbarSingleLine);
            bool isHorizontalSingle = (_mode == LayoutMode.Horizontal && _settings.HorizontalSingleLine);

            if (_mode == LayoutMode.Taskbar)
            {
                padV = 0;
                _rowH = isTaskbarSingle ? taskbarHeight : taskbarHeight / 2;
            }

            int totalWidth = pad * 2;
            float dpi = _dpiScale;

            using (var g = Graphics.FromHwnd(IntPtr.Zero))
            {
                foreach (var col in cols)
                {
                    int widthTop = MeasureMetricItem(g, col.Top, s);
                    int widthBottom = MeasureMetricItem(g, col.Bottom, s);
                    col.ColumnWidth = Math.Max(widthTop, widthBottom);
                    totalWidth += col.ColumnWidth;
                }
            }

            int gapBase = (_mode == LayoutMode.Taskbar) ? s.Gap : _settings.HorizontalItemSpacing;
            int gap = (int)Math.Round(gapBase * dpi);

            if (cols.Count > 1) totalWidth += (cols.Count - 1) * gap;
            int naturalWidth = totalWidth;

            int visibleCount = cols.Count;
            int targetWidth = naturalWidth;
            if (_mode == LayoutMode.Horizontal && _settings.HorizontalWidth > 0)
            {
                float layoutScale = _t.Layout.LayoutScale;
                if (layoutScale <= 0f) layoutScale = 1f;
                targetWidth = Math.Max(pad * 2, (int)Math.Round(_settings.HorizontalWidth * layoutScale));

                int WidthForCount(int count)
                {
                    if (count <= 0) return pad * 2;
                    int w = pad * 2;
                    for (int i = 0; i < count; i++) w += cols[i].ColumnWidth;
                    if (count > 1) w += (count - 1) * gap;
                    return w;
                }

                while (visibleCount > 0 && WidthForCount(visibleCount) > targetWidth)
                    visibleCount--;
            }
            PanelWidth = targetWidth;

            int x = pad;

            for (int i = 0; i < cols.Count; i++)
            {
                var col = cols[i];
                if (i >= visibleCount)
                {
                    col.Bounds = Rectangle.Empty;
                    col.BoundsTop = Rectangle.Empty;
                    col.BoundsBottom = Rectangle.Empty;
                    continue;
                }

                int colHeight;
                if (isTaskbarSingle || isHorizontalSingle)
                    colHeight = _rowH;
                else
                    colHeight = _rowH * 2;

                col.Bounds = new Rectangle(x, padV, col.ColumnWidth, colHeight);

                if (_mode == LayoutMode.Taskbar)
                {
                    int fixOffset = 1;

                    if (isTaskbarSingle) {
                        col.BoundsTop = new Rectangle(x, col.Bounds.Y + fixOffset, col.ColumnWidth, colHeight);
                        col.BoundsBottom = Rectangle.Empty;
                    } else {
                        col.BoundsTop = new Rectangle(x, col.Bounds.Y + s.VOff + fixOffset, col.ColumnWidth, _rowH - s.VOff);
                        col.BoundsBottom = new Rectangle(x, col.Bounds.Y + _rowH - s.VOff + fixOffset, col.ColumnWidth, _rowH);
                    }
                }
                else
                {
                    if (isHorizontalSingle)
                    {
                        col.BoundsTop = new Rectangle(col.Bounds.X, col.Bounds.Y, col.Bounds.Width, _rowH);
                        col.BoundsBottom = Rectangle.Empty;
                    }
                    else
                    {
                        col.BoundsTop = new Rectangle(col.Bounds.X, col.Bounds.Y, col.Bounds.Width, _rowH);
                        col.BoundsBottom = new Rectangle(col.Bounds.X, col.Bounds.Y + _rowH, col.Bounds.Width, _rowH);
                    }
                }

                x += col.ColumnWidth + gap;
            }

            return padV * 2 + ((isTaskbarSingle || isHorizontalSingle) ? _rowH : _rowH * 2);
        }

        private int MeasureMetricItem(Graphics g, MetricItem item, Settings.TBStyle s)
        {
            if (item == null) return 0;

            float dpi = _dpiScale;


            if (string.IsNullOrEmpty(item.ShortLabel) || item.ShortLabel == " ")
            {

                string valText = item.TextValue ?? item.GetFormattedText(true);
                if (string.IsNullOrEmpty(valText)) return 0;

                Font valFont;
                bool disposeFont = false;

                if (_mode == LayoutMode.Taskbar)
                {
                    valFont = new Font(s.Font, s.Size, s.Bold ? FontStyle.Bold : FontStyle.Regular);
                    disposeFont = true;
                }
                else
                {
                    valFont = _t.FontItem;
                }

                try
                {
                    int w = TextRenderer.MeasureText(g, valText, valFont,
                        new Size(int.MaxValue, int.MaxValue),
                        TextFormatFlags.NoPadding).Width;


                    return w + 4;
                }
                finally
                {
                    if (disposeFont) valFont.Dispose();
                }
            }
            else
            {

                // 1. Label
                string label = item.ShortLabel;
                Font labelFont, valueFont;
                bool disposeFont = false;

                if (_mode == LayoutMode.Taskbar)
                {
                    var fs = s.Bold ? FontStyle.Bold : FontStyle.Regular;
                    var f = new Font(s.Font, s.Size, fs);
                    labelFont = f; valueFont = f;
                    disposeFont = true;
                }
                else
                {
                    labelFont = _t.FontItem;
                    valueFont = _t.FontValue;
                }

                try
                {
                    int wLabel = TextRenderer.MeasureText(g, label, labelFont,
                        new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Width;


                    string sample = GenerateSampleText(item);

                    int wValue = TextRenderer.MeasureText(g, sample, valueFont,
                        new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding).Width;

                    // 3. Padding
                    int paddingX;
                    if (_mode == LayoutMode.Taskbar || _settings.HorizontalFollowsTaskbar)
                        paddingX = (int)Math.Round(s.Inner * dpi);
                    else
                        paddingX = (int)Math.Round(_settings.HorizontalInnerSpacing * dpi);

                    return wLabel + wValue + paddingX;
                }
                finally
                {
                    if (disposeFont)
                    {
                        labelFont.Dispose();
                        // valueFont is same reference as labelFont in Taskbar mode
                    }
                }
            }
        }

        private string GenerateSampleText(MetricItem item)
        {

            string val = item.TextValue ?? "";



            string rawUnit = MetricUtils.GetUnitStr(item.Key, 0, MetricUtils.UnitContext.Taskbar);


            if (string.IsNullOrEmpty(val) && !item.Key.StartsWith("DASH.", StringComparison.OrdinalIgnoreCase))
            {
                val = MetricUtils.GetSampleValueStr(item.Key);


                var type = MetricUtils.GetType(item.Key);
                if (type == MetricType.DataSpeed || type == MetricType.DataSize)
                {
                    rawUnit = "MB";
                }
            }


            string userFmt = item.BoundConfig?.UnitTaskbar;
            string unit = MetricUtils.GetDisplayUnit(item.Key, rawUnit, userFmt);



            bool appendUnit = !string.IsNullOrEmpty(unit) && !val.EndsWith(unit);
            int totalLen = val.Length + (appendUnit ? unit.Length : 0);

            return string.Create(totalLen, (val, unit, appendUnit), (span, state) =>
            {
                var (v, u, append) = state;
                int pos = 0;


                foreach (char c in v)
                {
                    span[pos++] = char.IsDigit(c) ? '0' : c;
                }


                if (append)
                {
                    foreach (char c in u)
                    {
                        span[pos++] = char.IsDigit(c) ? '0' : c;
                    }
                }
            });
        }


        public string GetLayoutSignature(List<Column> cols)
        {
            if (cols == null || cols.Count == 0) return "";

            unchecked
            {
                int hash = 17;
                foreach (var col in cols)
                {

                    void AddItemToHash(MetricItem? item)
                    {
                        if (item == null) return;
                        string text = item.TextValue ?? item.GetFormattedText(true);
                        hash = hash * 31 + text.Length;

                        foreach (char c in text) if (!char.IsDigit(c)) hash = (hash << 5) - hash + c;
                    }

                    AddItemToHash(col.Top);
                    AddItemToHash(col.Bottom);
                }
                return hash.ToString();
            }
        }
    }

    public class Column
    {
        public MetricItem? Top;
        public MetricItem? Bottom;

        public int ColumnWidth;
        public Rectangle Bounds = Rectangle.Empty;


        public Rectangle BoundsTop = Rectangle.Empty;
        public Rectangle BoundsBottom = Rectangle.Empty;
    }
}
