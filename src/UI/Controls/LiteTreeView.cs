using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using LibreHardwareMonitor.Hardware;
using LiteMonitor.src.Core;

namespace LiteMonitor.src.UI.Controls
{
    public class LiteTreeView : TreeView
    {
        private static readonly Brush _selectBgBrush = new SolidBrush(Color.FromArgb(204, 232, 255));
        private static readonly Brush _hoverBrush = new SolidBrush(Color.FromArgb(250, 250, 250));
        private static readonly Pen _linePen = new Pen(Color.FromArgb(240, 240, 240));
        private static readonly Brush _chevronBrush = new SolidBrush(Color.Gray);

        private Font _baseFont;
        private Font _boldFont;


        private TreeNode _hoverNode;


        public int ColValueWidth { get; set; } = 70;
        public int ColMaxWidth { get; set; } = 70;
        public int RightMargin { get; set; } = 6;
        public int IconWidth { get; set; } = 20;

        public LiteTreeView()
        {


            this.SetStyle(
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw, true);

            this.DrawMode = TreeViewDrawMode.OwnerDrawText;
            this.ShowLines = false;
            this.ShowPlusMinus = false;
            this.FullRowSelect = true;
            this.BorderStyle = BorderStyle.None;
            this.BackColor = Color.White;
            this.ItemHeight = UIUtils.S(28);

            _baseFont = new Font("Microsoft YaHei UI", 9f);
            _boldFont = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            this.Font = _baseFont;
        }


        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x02000000;
                return cp;
            }
        }



        public void InvalidateSensorValue(TreeNode node)
        {
            if (node == null || node.Bounds.Height <= 0) return;


            // ColMaxWidth(70) + ColValueWidth(70) + RightMargin(6) + Spacing(25) + Padding(10) ≈ 181

            int refreshWidth = UIUtils.S(ColMaxWidth + ColValueWidth + RightMargin + 40);

            int safeWidth = this.ClientSize.Width;
            if (refreshWidth > safeWidth) refreshWidth = safeWidth;


            Rectangle dirtyRect = new Rectangle(safeWidth - refreshWidth, node.Bounds.Y, refreshWidth, node.Bounds.Height);

            this.Invalidate(dirtyRect);
        }


        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            TreeNode currentNode = this.GetNodeAt(e.Location);
            if (currentNode != _hoverNode)
            {

                if (_hoverNode != null && _hoverNode.Bounds.Height > 0)
                    this.Invalidate(new Rectangle(0, _hoverNode.Bounds.Y, this.Width, _hoverNode.Bounds.Height));

                _hoverNode = currentNode;


                if (_hoverNode != null && _hoverNode.Bounds.Height > 0)
                    this.Invalidate(new Rectangle(0, _hoverNode.Bounds.Y, this.Width, _hoverNode.Bounds.Height));
            }
        }


        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverNode != null)
            {
                this.Invalidate(new Rectangle(0, _hoverNode.Bounds.Y, this.Width, _hoverNode.Bounds.Height));
                _hoverNode = null;
            }
        }


        protected override void OnMouseDown(MouseEventArgs e)
        {

            if (e.Button == MouseButtons.Right)
            {
                var node = this.GetNodeAt(e.X, e.Y);
                if (node != null)
                {
                    this.SelectedNode = node;
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnDrawNode(DrawTreeNodeEventArgs e)
        {

            if (e.Bounds.Height <= 0 || e.Bounds.Width <= 0) return;

            var g = e.Graphics;

            g.SmoothingMode = SmoothingMode.HighQuality;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            int w = this.ClientSize.Width;
            Rectangle fullRow = new Rectangle(0, e.Bounds.Y, w, this.ItemHeight);


            bool isSelected = (e.State & TreeNodeStates.Selected) != 0;
            bool isHot = (e.Node == _hoverNode);

            if (isSelected) g.FillRectangle(_selectBgBrush, fullRow);
            else if (isHot) g.FillRectangle(_hoverBrush, fullRow);
            else g.FillRectangle(Brushes.White, fullRow);

            if (!isSelected)
                g.DrawLine(_linePen, 0, fullRow.Bottom - 1, w, fullRow.Bottom - 1);


            int baseIndent = e.Node.Level * UIUtils.S(20);
            Rectangle chevronRect = new Rectangle(baseIndent + UIUtils.S(5), fullRow.Y, UIUtils.S(IconWidth), fullRow.Height);



            int rightZoneWidth = UIUtils.S(ColMaxWidth + ColValueWidth + RightMargin + 25);
            int rightZoneStart = w - rightZoneWidth;


            int xMax = w - UIUtils.S(RightMargin) - UIUtils.S(25) - UIUtils.S(ColMaxWidth);
            Rectangle maxRect = new Rectangle(xMax, fullRow.Y, UIUtils.S(ColMaxWidth), fullRow.Height);

            int xValue = xMax - UIUtils.S(20) - UIUtils.S(ColValueWidth);
            Rectangle valRect = new Rectangle(xValue, fullRow.Y, UIUtils.S(ColValueWidth), fullRow.Height);


            if (e.Node.Nodes.Count > 0) DrawChevron(g, chevronRect, e.Node.IsExpanded);


            if (e.Node.Tag is ISensor sensor)
            {
                string maxStr = FormatValue(sensor.Max, sensor.SensorType);
                TextRenderer.DrawText(g, maxStr, _baseFont, maxRect, Color.DimGray,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.SingleLine);

                string valStr = FormatValue(sensor.Value, sensor.SensorType);
                Color valColor = GetColorByType(sensor.SensorType);
                TextRenderer.DrawText(g, valStr, _baseFont, valRect, valColor,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.SingleLine);
            }


            Color txtColor;
            Font font;


            if (e.Node.Tag is IHardware) { font = _boldFont; txtColor = Color.FromArgb(20, 20, 20); }
            else if (e.Node.Tag is ISensor) { font = _baseFont; txtColor = Color.Black; }
            else { font = _boldFont; txtColor = Color.FromArgb(30, 30, 30); }

            int textStartX = chevronRect.Right + UIUtils.S(5);



            Rectangle textRect;

            TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;


            if (e.Node.Tag is ISensor)
            {

                int maxTextWidth = rightZoneStart - textStartX - UIUtils.S(10);
                if (maxTextWidth < 10) maxTextWidth = 10;

                textRect = new Rectangle(textStartX, fullRow.Y, maxTextWidth, fullRow.Height);


                flags |= TextFormatFlags.EndEllipsis;
            }
            else
            {


                int maxTextWidth = w - UIUtils.S(RightMargin) - textStartX;
                textRect = new Rectangle(textStartX, fullRow.Y, maxTextWidth, fullRow.Height);
            }


            TextRenderer.DrawText(g, e.Node.Text, font, textRect, txtColor, flags);

        }
        private void DrawChevron(Graphics g, Rectangle rect, bool expanded)
        {
            int cx = rect.X + rect.Width / 2;
            int cy = rect.Y + rect.Height / 2;
            int size = UIUtils.S(4);

            using (Pen p = new Pen(_chevronBrush, 1.5f))
            {
                if (expanded) // V
                {
                    g.DrawLine(p, cx - size, cy - 2, cx, cy + 3);
                    g.DrawLine(p, cx, cy + 3, cx + size, cy - 2);
                }
                else // >
                {
                    g.DrawLine(p, cx - 2, cy - size, cx + 2, cy);
                    g.DrawLine(p, cx + 2, cy, cx - 2, cy + size);
                }
            }
        }

        private Color GetColorByType(SensorType type)
        {
            switch (type) {
                case SensorType.Temperature: return Color.FromArgb(200, 60, 0);
                case SensorType.Load: return Color.FromArgb(0, 100, 0);
                case SensorType.Power: return Color.Purple;
                case SensorType.Clock: return Color.DarkBlue;

                default: return Color.FromArgb(34, 139, 34); // ForestGreen
            }
        }

        private string FormatValue(float? val, SensorType type)
        {
            if (!val.HasValue) return "-";
            float v = val.Value;


            if (type == SensorType.Data) return MetricUtils.FormatDataSize((double)v * 1073741824.0);
            if (type == SensorType.SmallData) return MetricUtils.FormatDataSize((double)v * 1048576.0);

            if (type == SensorType.Throughput)
            {
                string dummyKey = "NET.Throughput";
                return MetricUtils.GetValueStr(dummyKey, v) + MetricUtils.GetUnitStr(dummyKey, v, MetricUtils.UnitContext.Panel);
            }


            string key = type switch
            {
                SensorType.Voltage => "VOLTAGE",
                SensorType.Clock => "CLOCK",
                SensorType.Temperature => "TEMP",
                SensorType.Load => "LOAD",
                SensorType.Level => "LOAD",
                SensorType.Fan => "FAN",
                SensorType.Power => "POWER",
                _ => ""
            };

            if (string.IsNullOrEmpty(key)) return $"{v:F1}";


            return MetricUtils.GetValueStr(key, v) + MetricUtils.GetUnitStr(key, v, MetricUtils.UnitContext.Panel);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            var node = this.GetNodeAt(e.X, e.Y);
            if (node != null && node.Nodes.Count > 0)
            {

                int baseIndent = node.Level * UIUtils.S(20);

                int clickAreaStart = baseIndent;
                int clickAreaEnd = baseIndent + UIUtils.S(IconWidth) + UIUtils.S(15);


                if (e.X >= clickAreaStart && e.X <= clickAreaEnd)
                {
                    if (node.IsExpanded) node.Collapse(); else node.Expand();
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _baseFont?.Dispose(); _boldFont?.Dispose(); }
            base.Dispose(disposing);
        }
    }
}