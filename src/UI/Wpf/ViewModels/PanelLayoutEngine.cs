using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using PCMonitoring.src.Core;
using PCMonitoring.src.UI.Wpf.Services;

namespace PCMonitoring.src.UI.Wpf.ViewModels
{
    public interface ITextMeasurer
    {
        double MeasureText(string? text, FontSpec font);
        double LineHeight(FontSpec font);
    }

    public enum PanelHitKind
    {
        None,
        Item,
        GroupTitle,
        MainTitle
    }

    public sealed class PanelHit
    {
        public PanelHitKind Kind { get; init; }
        public MonitorItemConfig? Config { get; init; }
        public string Label { get; init; } = "";
        public string GroupKey { get; init; } = "";
        public string GroupLabel { get; init; } = "";
        public bool TaskbarMode { get; init; }
    }

    public sealed class PlacedMetric
    {
        public MetricItem Item { get; init; } = null!;
        public Rect Bounds { get; init; }
        public MetricRenderStyle Style { get; init; }
        public Rect LabelRect { get; init; }
        public Rect ValueRect { get; init; }
        public Rect BarRect { get; init; }
        public bool IsLast { get; init; }
    }

    public sealed class PlacedGroup
    {
        public GroupLayoutInfo Group { get; init; } = null!;
        public Rect Bounds { get; init; }
        public Rect TitleRect { get; init; }
        public bool HideTitle { get; init; }
        public string Label { get; init; } = "";
        public List<PlacedMetric> Items { get; init; } = new();
    }

    public sealed class PlacedColumn
    {
        public MetricItem? Top { get; init; }
        public MetricItem? Bottom { get; init; }
        public double ColumnWidth { get; init; }
        public Rect Bounds { get; init; }
        public Rect BoundsTop { get; init; }
        public Rect BoundsBottom { get; init; }
    }

    public sealed class VerticalLayoutResult
    {
        public double Width { get; init; }
        public double Height { get; init; }
        public bool ShowMainTitle { get; init; }
        public Rect MainTitleRect { get; init; }
        public List<PlacedGroup> Groups { get; init; } = new();
    }

    public sealed class HorizontalLayoutResult
    {
        public PanelStyle Style { get; init; } = null!;
        public double Width { get; init; }
        public double Height { get; init; }
        public double RowHeight { get; init; }
        public bool SingleLine { get; init; }
        public int VisibleCount { get; init; }
        public int NaturalCount { get; init; }
        public double NaturalWidth { get; init; }
        public List<PlacedColumn> Columns { get; init; } = new();
    }

    public sealed class PanelSnapshot
    {
        public bool IsHorizontal { get; init; }
        public PanelStyle Style { get; init; } = null!;
        public double Width { get; init; }
        public double Height { get; init; }
        public VerticalLayoutResult? Vertical { get; init; }
        public HorizontalLayoutResult? Horizontal { get; init; }
        public bool ShowMainTitle { get; init; }
        public string MainTitle { get; init; } = "";
        public int Version { get; init; }
    }

    /// <summary>
    /// Pure layout rules for the monitoring panel. No WinForms/GDI dependencies.
    /// </summary>
    public static class PanelLayoutEngine
    {
        private static bool IsTwoColumnGroup(string groupName)
        {
            return groupName.Equals("NET", StringComparison.OrdinalIgnoreCase) ||
                   groupName.Equals("DISK", StringComparison.OrdinalIgnoreCase) ||
                   groupName.Equals("DATA", StringComparison.OrdinalIgnoreCase);
        }

        public static VerticalLayoutResult BuildVertical(
            IReadOnlyList<GroupLayoutInfo> groups,
            PanelStyle style,
            double panelWidth,
            bool showMainTitleFlag,
            string mainTitle,
            double targetHeightDip = 0)
        {
            var baseLayout = BuildVerticalCore(groups, style, panelWidth, showMainTitleFlag, mainTitle, 1.0, 0);
            if (targetHeightDip <= baseLayout.Height + 0.5)
                return baseLayout;

            // Stretch vertical metrics (row heights, vertical paddings/gaps) so the content fills the window.
            double vScale = targetHeightDip / Math.Max(1.0, baseLayout.Height);
            var layout = BuildVerticalCore(groups, style, panelWidth, showMainTitleFlag, mainTitle, vScale, 0);
            if (layout.Height > 0.5 && Math.Abs(layout.Height - targetHeightDip) > 0.5)
            {
                double ratio = targetHeightDip / layout.Height;
                if (double.IsFinite(ratio) && ratio > 0.1 && ratio < 10)
                {
                    vScale *= ratio;
                    layout = BuildVerticalCore(groups, style, panelWidth, showMainTitleFlag, mainTitle, vScale, 0);
                }
            }
            if (layout.Height < targetHeightDip - 0.5)
            {
                layout = BuildVerticalCore(groups, style, panelWidth, showMainTitleFlag, mainTitle, vScale, targetHeightDip - layout.Height);
            }
            else if (layout.Height > targetHeightDip + 0.5)
            {
                double ratio = targetHeightDip / layout.Height;
                double adjScale = vScale * ratio;
                layout = BuildVerticalCore(groups, style, panelWidth, showMainTitleFlag, mainTitle, adjScale, 0);
                if (layout.Height < targetHeightDip - 0.5)
                    layout = BuildVerticalCore(groups, style, panelWidth, showMainTitleFlag, mainTitle, adjScale, targetHeightDip - layout.Height);
            }
            return layout;
        }

        private static VerticalLayoutResult BuildVerticalCore(
            IReadOnlyList<GroupLayoutInfo> groups,
            PanelStyle style,
            double panelWidth,
            bool showMainTitleFlag,
            string mainTitle,
            double vScale,
            double extraBottom)
        {
            double s = style.Scale <= 0 ? 1.0 : style.Scale;
            if (vScale <= 0.05) vScale = 1.0;
            double innerPad = 10 * s;
            double innerPadTotal = innerPad * 2;
            double barMinH = 4 * s;
            double barBotGap = 3 * s;

            double padX = style.Padding;
            double padY = style.Padding * vScale;
            double itemGapV = style.ItemGap * vScale;

            double x = padX - 1;
            double y = padY;
            double w = Math.Max(0, panelWidth - padX * 2);
            double rowH = style.RowHeight * vScale;

            string title = mainTitle ?? "";
            bool showTitle = showMainTitleFlag && !string.IsNullOrEmpty(title) && title != "Title";
            double titleH = style.TitleFont.LineHeight + 4 * s;
            Rect mainTitleRect = new Rect(padX, padY, Math.Max(0, panelWidth - padX * 2), titleH);
            if (showTitle)
            {
                y += rowH + padY;
            }

            var placedGroups = new List<PlacedGroup>();

            for (int idx = 0; idx < groups.Count; idx++)
            {
                var g = groups[idx];
                bool isDashboard = g.GroupName.Equals("DASH", StringComparison.OrdinalIgnoreCase);
                bool isTwoColumnGroup = IsTwoColumnGroup(g.GroupName);

                double groupPaddingBase = style.GroupPadding;
                if (isDashboard) groupPaddingBase = Math.Max(2, groupPaddingBase / 2);
                double groupPadding = groupPaddingBase * vScale;

                double itemY = y + groupPadding;
                if (isTwoColumnGroup) itemY += itemGapV / 2;
                double startItemY = itemY;

                var placedItems = new List<PlacedMetric>();
                var buffer2Col = new List<MetricItem>();
                double listRowH = rowH * 0.8;

                void FlushBuffer()
                {
                    if (buffer2Col.Count == 0) return;
                    double twoLineH = rowH;
                    double colWidth = w / 2;
                    for (int i = 0; i < buffer2Col.Count; i++)
                    {
                        var it = buffer2Col[i];
                        it.Style = MetricRenderStyle.TwoColumn;
                        double itemX = i == 0 ? x : x + colWidth;
                        var bounds = new Rect(itemX, itemY, colWidth, twoLineH);
                        double halfH = twoLineH / 2;
                        placedItems.Add(new PlacedMetric
                        {
                            Item = it,
                            Style = MetricRenderStyle.TwoColumn,
                            Bounds = bounds,
                            LabelRect = new Rect(itemX, itemY, colWidth, halfH),
                            ValueRect = new Rect(itemX, itemY + halfH, colWidth, twoLineH - halfH),
                            BarRect = Rect.Empty,
                            IsLast = false
                        });
                    }
                    itemY += twoLineH + itemGapV;
                    buffer2Col.Clear();
                }

                for (int itemIndex = 0; itemIndex < g.Items.Count; itemIndex++)
                {
                    var it = g.Items[itemIndex];
                    if (isDashboard)
                    {
                        FlushBuffer();
                        it.Style = MetricRenderStyle.TextOnly;
                        var bounds = new Rect(x, itemY, w, listRowH);
                        var inner = new Rect(x + innerPad, itemY, Math.Max(0, w - innerPadTotal), listRowH);
                        placedItems.Add(new PlacedMetric
                        {
                            Item = it,
                            Style = MetricRenderStyle.TextOnly,
                            Bounds = bounds,
                            LabelRect = inner,
                            ValueRect = inner,
                            BarRect = Rect.Empty,
                            IsLast = itemIndex == g.Items.Count - 1
                        });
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
                        var bounds = new Rect(x, itemY, w, rowH);
                        var inner = new Rect(x + innerPad, itemY, Math.Max(0, w - innerPadTotal), rowH);
                        double topH = inner.Height * 0.60;
                        var topRect = new Rect(inner.X, inner.Y, inner.Width, topH);
                        double barH = Math.Max(barMinH, inner.Height * 0.23);
                        double barY = inner.Bottom - barH - barBotGap;
                        placedItems.Add(new PlacedMetric
                        {
                            Item = it,
                            Style = MetricRenderStyle.StandardBar,
                            Bounds = bounds,
                            LabelRect = topRect,
                            ValueRect = topRect,
                            BarRect = new Rect(inner.X, barY, inner.Width, barH),
                            IsLast = itemIndex == g.Items.Count - 1
                        });
                        itemY += rowH + itemGapV;
                    }
                }
                FlushBuffer();

                double contentHeight = itemY - startItemY;
                if (!isDashboard && !isTwoColumnGroup && contentHeight > 0)
                    contentHeight -= itemGapV;

                double groupHeight = groupPadding * 2 + contentHeight;
                var groupBounds = new Rect(x, y, w, groupHeight);

                double groupTitleH = style.GroupFont.LineHeight;
                double titleY = groupBounds.Y - style.GroupTitleOffset * vScale - groupTitleH;
                double extraH = 8 * s;
                Rect groupTitleRect = new Rect(
                    groupBounds.X + groupPadding,
                    Math.Max(0, titleY - extraH / 2),
                    Math.Max(0, groupBounds.Width - groupPadding * 2),
                    groupTitleH + extraH);

                placedGroups.Add(new PlacedGroup
                {
                    Group = g,
                    Bounds = groupBounds,
                    TitleRect = groupTitleRect,
                    HideTitle = g.HideTitle,
                    Label = string.IsNullOrEmpty(g.Label) ? g.GroupName : g.Label,
                    Items = placedItems
                });

                if (idx < groups.Count - 1)
                    y += groupHeight + style.GroupSpacing * vScale + style.GroupBottom * vScale;
                else
                    y += groupHeight;
            }

            return new VerticalLayoutResult
            {
                Width = panelWidth,
                Height = Math.Max(1, y + padY + Math.Max(0, extraBottom)),
                ShowMainTitle = showTitle,
                MainTitleRect = mainTitleRect,
                Groups = placedGroups
            };
        }

        public static HorizontalLayoutResult BuildMainHorizontal(
            IReadOnlyList<Column> cols,
            PanelStyle style,
            ITextMeasurer measurer,
            bool singleLine,
            double itemGap,
            double innerSpacing,
            double targetWidthDip,
            double targetHeightDip = 0)
        {
            const double MaxHeightScale = 2.4;
            const double MaxFontScale = 1.35;

            double pad = style.Padding;
            double padV = pad / 2;
            int rows = singleLine ? 1 : 2;
            double baseRowH = Math.Max(measurer.LineHeight(style.ItemFont), measurer.LineHeight(style.ValueFont));
            double naturalHeight = padV * 2 + rows * baseRowH;
            var effectiveStyle = style;
            double rowH = baseRowH;

            if (targetHeightDip > 0)
            {
                // Horizontal mode has only 1-2 rows. Scaling fonts linearly with a tall
                // window used to turn a handful of metrics into huge text and hide most
                // columns. Keep the requested height within a sane range and only
                // moderately scale text; rows themselves still fill the height.
                double cappedHeight = Math.Min(targetHeightDip, naturalHeight * MaxHeightScale);
                double usable = Math.Max(1, cappedHeight - padV * 2);
                double factor = usable / (rows * baseRowH);
                factor = Math.Clamp(factor, 0.35, MaxFontScale);
                if (Math.Abs(factor - 1.0) > 0.02)
                {
                    effectiveStyle = style.WithScaledFonts(factor);
                }
                rowH = usable / rows;
            }

            return BuildHorizontalCore(cols, effectiveStyle, measurer, singleLine, false, rowH, pad, padV, itemGap, innerSpacing, targetWidthDip, 0, 0, 0);
        }

        /// <summary>
        /// Taskbar horizontal layout. All arguments are in DIP; panelHeight is the taskbar row height in DIP.
        /// </summary>
        public static HorizontalLayoutResult BuildTaskbarHorizontal(
            IReadOnlyList<Column> cols,
            PanelStyle style,
            ITextMeasurer measurer,
            bool singleLine,
            double itemGap,
            double innerSpacing,
            double pad,
            double panelHeight,
            double vOff)
        {
            double rowH = singleLine ? panelHeight : panelHeight / 2.0;
            return BuildHorizontalCore(cols, style, measurer, singleLine, true, rowH, pad, 0, itemGap, innerSpacing, 0, vOff, panelHeight, 0);
        }

        private static HorizontalLayoutResult BuildHorizontalCore(
            IReadOnlyList<Column> cols,
            PanelStyle style,
            ITextMeasurer measurer,
            bool singleLine,
            bool taskbarMode,
            double rowH,
            double pad,
            double padV,
            double gap,
            double innerSpacing,
            double targetWidthDip,
            double vOff,
            double taskbarPanelHeight,
            double targetHeightDip)
        {
            var widths = new int[cols.Count];
            double totalWidth = pad * 2;
            for (int i = 0; i < cols.Count; i++)
            {
                var col = cols[i];
                int wTop = MeasureMetricItem(col.Top, style, measurer, taskbarMode, innerSpacing);
                int wBottom = MeasureMetricItem(col.Bottom, style, measurer, taskbarMode, innerSpacing);
                widths[i] = Math.Max(wTop, wBottom);
                totalWidth += widths[i];
            }
            if (cols.Count > 1) totalWidth += (cols.Count - 1) * gap;
            double naturalWidth = totalWidth;

            int visibleCount = cols.Count;
            double targetWidth = naturalWidth;
            if (!taskbarMode && targetWidthDip > 0)
            {
                targetWidth = Math.Max(pad * 2, targetWidthDip);
                double WidthForCount(int count)
                {
                    if (count <= 0) return pad * 2;
                    double w = pad * 2;
                    for (int i = 0; i < count; i++) w += widths[i];
                    if (count > 1) w += (count - 1) * gap;
                    return w;
                }
                while (visibleCount > 0 && WidthForCount(visibleCount) > targetWidth)
                    visibleCount--;
            }

            double finalHeight = taskbarMode
                ? taskbarPanelHeight
                : padV * 2 + (singleLine ? rowH : rowH * 2);

            var placed = new List<PlacedColumn>(cols.Count);
            double x = pad;
            for (int i = 0; i < cols.Count; i++)
            {
                var col = cols[i];
                double colWidth = widths[i];
                if (i >= visibleCount)
                {
                    placed.Add(new PlacedColumn
                    {
                        Top = col.Top,
                        Bottom = col.Bottom,
                        ColumnWidth = colWidth,
                        Bounds = Rect.Empty,
                        BoundsTop = Rect.Empty,
                        BoundsBottom = Rect.Empty
                    });
                    continue;
                }

                double colHeight = singleLine ? rowH : rowH * 2;
                Rect bounds = taskbarMode
                    ? new Rect(x, 0, colWidth, colHeight)
                    : new Rect(x, padV, colWidth, colHeight);

                Rect boundsTop;
                Rect boundsBottom;
                if (taskbarMode)
                {
                    const double fixOffset = 1;
                    if (singleLine)
                    {
                        boundsTop = new Rect(x, bounds.Y + fixOffset, colWidth, colHeight);
                        boundsBottom = Rect.Empty;
                    }
                    else
                    {
                        boundsTop = new Rect(x, bounds.Y + vOff + fixOffset, colWidth, Math.Max(0, rowH - vOff));
                        boundsBottom = new Rect(x, bounds.Y + rowH - vOff + fixOffset, colWidth, rowH);
                    }
                }
                else if (singleLine)
                {
                    boundsTop = new Rect(x, bounds.Y, colWidth, rowH);
                    boundsBottom = Rect.Empty;
                }
                else
                {
                    boundsTop = new Rect(x, bounds.Y, colWidth, rowH);
                    boundsBottom = new Rect(x, bounds.Y + rowH, colWidth, rowH);
                }

                placed.Add(new PlacedColumn
                {
                    Top = col.Top,
                    Bottom = col.Bottom,
                    ColumnWidth = colWidth,
                    Bounds = bounds,
                    BoundsTop = boundsTop,
                    BoundsBottom = boundsBottom
                });
                x += colWidth + gap;
            }

            return new HorizontalLayoutResult
            {
                Style = style,
                Width = targetWidth,
                Height = finalHeight,
                RowHeight = rowH,
                SingleLine = singleLine,
                VisibleCount = visibleCount,
                NaturalCount = cols.Count,
                NaturalWidth = naturalWidth,
                Columns = placed
            };
        }

        public static int MeasureMetricItem(MetricItem? item, PanelStyle style, ITextMeasurer measurer, bool taskbarMode, double innerSpacing)
        {
            if (item == null) return 0;

            string shortLabel = item.ShortLabel;
            if (string.IsNullOrEmpty(shortLabel) || shortLabel == " ")
            {
                string valText = item.TextValue ?? item.GetFormattedText(true);
                if (string.IsNullOrEmpty(valText)) return 0;
                int w = (int)Math.Ceiling(measurer.MeasureText(valText, style.ItemFont));
                return w + 4;
            }
            else
            {
                string label = shortLabel;
                double wLabel = measurer.MeasureText(label, style.ItemFont);
                string sample = GenerateSampleText(item);
                double wValue = measurer.MeasureText(sample, style.ValueFont);
                return (int)Math.Ceiling(wLabel + wValue + innerSpacing);
            }
        }

        public static string GenerateSampleText(MetricItem item)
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

            string? userFmt = item.BoundConfig?.UnitTaskbar;
            string unit = MetricUtils.GetDisplayUnit(item.Key, rawUnit, userFmt);
            bool appendUnit = !string.IsNullOrEmpty(unit) && !val.EndsWith(unit, StringComparison.Ordinal);
            int totalLen = val.Length + (appendUnit ? unit.Length : 0);
            return string.Create(totalLen, (val, unit, appendUnit), (span, state) =>
            {
                var (v, u, append) = state;
                int pos = 0;
                foreach (char c in v) span[pos++] = char.IsDigit(c) ? '0' : c;
                if (append)
                {
                    foreach (char c in u) span[pos++] = char.IsDigit(c) ? '0' : c;
                }
            });
        }

        /// <summary>
        /// Taskbar vertical layout (vertical taskbar). Returns placed columns; mutates col.Bounds* as legacy code did.
        /// </summary>
        public static HorizontalLayoutResult BuildTaskbarVertical(
            IReadOnlyList<Column> cols,
            PanelStyle style,
            double taskbarWidth,
            double fontSizePt,
            double innerSpacing,
            double vOff)
        {
            double s = style.Scale <= 0 ? 1 : style.Scale;
            int w = (int)Math.Round(taskbarWidth);
            if (w < 20) w = 60;
            int itemHeight = (int)(fontSizePt * 1.5f * s * 96.0 / 72.0 + 6 * s);
            if (itemHeight < 20 * s) itemHeight = (int)(20 * s);
            int margin = (int)(Math.Max(0, innerSpacing * s) / 2.0);
            int contentWidth = w - margin * 2;
            int y = 0;
            var placed = new List<PlacedColumn>(cols.Count);
            foreach (var col in cols)
            {
                Rect topRect = Rect.Empty;
                Rect bottomRect = Rect.Empty;
                Rect bounds = Rect.Empty;
                if (col.Top != null)
                {
                    topRect = new Rect(margin, y, contentWidth, itemHeight);
                    y += itemHeight;
                }
                if (col.Bottom != null)
                {
                    bottomRect = new Rect(margin, y, contentWidth, itemHeight);
                    y += itemHeight;
                }
                if (col.Top != null && col.Bottom == null)
                {
                    bounds = topRect;
                }
                y += (int)Math.Round(vOff * s);
                placed.Add(new PlacedColumn
                {
                    Top = col.Top,
                    Bottom = col.Bottom,
                    ColumnWidth = contentWidth,
                    Bounds = bounds,
                    BoundsTop = topRect,
                    BoundsBottom = bottomRect
                });
            }
            return new HorizontalLayoutResult
            {
                Style = style,
                Width = w,
                Height = y,
                RowHeight = itemHeight,
                SingleLine = true,
                VisibleCount = cols.Count,
                NaturalCount = cols.Count,
                NaturalWidth = w,
                Columns = placed
            };
        }
    }
}
