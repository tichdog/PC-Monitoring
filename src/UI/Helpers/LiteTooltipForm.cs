using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using LiteMonitor.src.Core;

namespace LiteMonitor.src.UI.Helpers
{
    /// <summary>


    /// </summary>
    public class LiteTooltipForm : Form
    {

        private const int PADDING_X = 10;
        private const int PADDING_Y = 8;
        private const int ROW_HEIGHT = 22;
        private const int GROUP_GAP = 4;


        private List<GroupLayoutInfo>? _groups;
        private Theme? _theme;


        private int _totalWidth = 0;
        private int _totalHeight = 0;

        private float _scale = 1.0f;
        private bool _isBold = false;


        private Color _bgColor = Color.FromArgb(43, 45, 49);
        private Color _borderColor = Color.FromArgb(60, 60, 60);
        private Color _separatorColor = Color.FromArgb(80, 80, 80);

        public LiteTooltipForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            DoubleBuffered = true;
            BackColor = Color.Black;


            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        }

        protected override bool ShowWithoutActivation => true;

        /// <summary>

        /// </summary>
        public void SetData(List<GroupLayoutInfo> groups, Theme theme, double opacity, int fixedWidth, float scale, bool isBold)
        {
            _groups = groups;
            _theme = theme;
            _scale = scale;
            _isBold = isBold;
            this.Opacity = Math.Clamp(opacity, 0.1, 1.0);


            if (_theme != null)
            {




                Color windowBg = ThemeManager.ParseColor(_theme.Color.Background);
                Color groupBg = ThemeManager.ParseColor(_theme.Color.GroupBackground);
                _bgColor = BlendColor(windowBg, groupBg);


                _borderColor = ThemeManager.ParseColor(_theme.Color.BarBackground);
                _separatorColor = ThemeManager.ParseColor(_theme.Color.BarBackground);
            }

            CalculateLayout(fixedWidth);


            if (Visible)
            {
                Invalidate();
            }
        }

        /// <summary>

        /// </summary>
        private Color BlendColor(Color bg, Color fg)
        {

            float alpha = fg.A / 255f;
            float invAlpha = 1.0f - alpha;

            int r = (int)(fg.R * alpha + bg.R * invAlpha);
            int g = (int)(fg.G * alpha + bg.G * invAlpha);
            int b = (int)(fg.B * alpha + bg.B * invAlpha);


            return Color.FromArgb(255, Math.Clamp(r, 0, 255), Math.Clamp(g, 0, 255), Math.Clamp(b, 0, 255));
        }

        private int S(int val) => (int)(val * _scale);

        private void CalculateLayout(int fixedWidth)
        {
            if (_groups == null || _groups.Count == 0 || _theme == null)
            {
                Size = new Size(0, 0);
                return;
            }


            _totalWidth = fixedWidth;


            int paddingY = S(PADDING_Y);
            int groupGap = S(GROUP_GAP);
            int rowHeight = S(ROW_HEIGHT);


            int totalLines = _groups.Sum(g => g.Items.Count);
            int totalGaps = Math.Max(0, _groups.Count - 1);


            int contentHeight = (totalLines * rowHeight) + (totalGaps * (groupGap * 2 + 1));
            _totalHeight = paddingY * 2 + contentHeight;


            if (Width != _totalWidth || Height != _totalHeight)
            {
                Size = new Size(_totalWidth, _totalHeight);
            }

            Region = null;
        }

        public void UpdatePosition(Rectangle targetRect, Point cursorPosition)
        {
            var screen = Screen.FromRectangle(targetRect);
            Rectangle workArea = screen.WorkingArea;


            int w = Width;
            int h = Height;


            bool isVerticalTaskbar = targetRect.Height > targetRect.Width;

            int x, y;

            if (isVerticalTaskbar)
            {


                y = cursorPosition.Y - (h / 2);



                bool isRightSide = (targetRect.Left + targetRect.Width / 2) > (workArea.Left + workArea.Width / 2);

                if (isRightSide)
                {

                    x = targetRect.Left - w - S(4);

                    if (x < workArea.Left) x = workArea.Left + 4;
                }
                else
                {

                    x = targetRect.Right + S(4);

                    if (x + w > workArea.Right) x = workArea.Right - w - 4;
                }


                if (y < workArea.Top) y = workArea.Top + 4;
                if (y + h > workArea.Bottom) y = workArea.Bottom - h - 4;
            }
            else
            {



                x = cursorPosition.X - (w / 2);


                y = targetRect.Top - h - S(4);


                if (x < workArea.Left) x = workArea.Left + 4;
                if (x + w > workArea.Right) x = workArea.Right - w - 4;



                bool isBottomSide = targetRect.Top > (workArea.Top + workArea.Height / 2);

                if (isBottomSide)
                {

                    if (y < workArea.Top) y = workArea.Top + 2;
                    if (y + h > workArea.Bottom) y = workArea.Bottom - h - 2;
                }
                else
                {

                    y = targetRect.Bottom + S(4);
                    if (y + h > workArea.Bottom) y = workArea.Bottom - h - 2;
                }
            }


            if (Location.X != x || Location.Y != y)
            {
                Location = new Point(x, y);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {

            var g = e.Graphics;
            g.PixelOffsetMode = PixelOffsetMode.None;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;


            using (var b = new SolidBrush(_bgColor))
            {
                g.FillRectangle(b, ClientRectangle);
            }






            using (var p = new Pen(_borderColor))
            {
                g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            }

            if (_groups == null || _theme == null) return;


            int paddingX = S(PADDING_X);
            int paddingY = S(PADDING_Y);
            int rowHeight = S(ROW_HEIGHT);
            int groupGap = S(GROUP_GAP);

            int currentY = paddingY;


            Color labelColor = ThemeManager.ParseColor(_theme.Color.TextPrimary);
            using var penSep = new Pen(_separatorColor);


            var smallFont = UIUtils.GetFont(_theme.FontItem.FontFamily.Name, Math.Max(8f, _theme.FontItem.Size - 0.5f), _isBold);

            for (int i = 0; i < _groups.Count; i++)
            {
                var group = _groups[i];


                if (i > 0)
                {
                    currentY += groupGap;
                    g.DrawLine(penSep, paddingX, currentY, Width - paddingX, currentY);
                    currentY += 1 + groupGap;
                }


                foreach (var item in group.Items)
                {

                    string label = item.Label;
                    if (string.IsNullOrEmpty(label)) label = item.Key;

                    var rectLabel = new Rectangle(paddingX, currentY, Width - paddingX * 2, rowHeight);

                    TextRenderer.DrawText(g, label, smallFont, rectLabel, labelColor,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);


                    string valText = item.GetFormattedText(false);
                    Color valColor = item.GetTextColor(_theme);

                    TextRenderer.DrawText(g, valText, smallFont, rectLabel, valColor,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);

                    currentY += rowHeight;
                }
            }
        }
    }
}
