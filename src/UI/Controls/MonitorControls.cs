using System;
using System.Drawing;
using System.Windows.Forms;
using LiteMonitor.src.Core;
using LiteMonitor.src.SystemServices.InfoService; // [New]

namespace LiteMonitor.src.UI.Controls
{
    public static class MonitorLayout
    {
        public static readonly int H_ROW = UIUtils.S(44);

        public static readonly int X_COL1 = UIUtils.S(20);
        public static readonly int X_COL2 = UIUtils.S(140);


        public static readonly int X_COL_UNIT = UIUtils.S(300);


        public static readonly int X_COL3 = UIUtils.S(390);
        public static readonly int X_COL4 = UIUtils.S(510);


        public static readonly int X_ID = X_COL1;
        public static readonly int X_NAME = X_COL2;
        public static readonly int X_SWITCH = X_COL3;
        public static readonly int X_SORT = X_COL4;
    }

    public class MonitorItemRow : Panel
    {
        public MonitorItemConfig Config { get; private set; }

        private Label _lblId;
        private Label _lblName;

        private LiteUnderlineInput _inputName;
        private LiteUnderlineInput _inputShort;


        private LiteUnderlineInput _inputUnit;

        private LiteCheck _chkPanel;
        private LiteCheck _chkTaskbar;

        private LiteSortBtn _btnUp;
        private LiteSortBtn _btnDown;

        private bool _isTaskbarMode = false;

        public event EventHandler MoveUp;
        public event EventHandler MoveDown;


        public MonitorItemRow(MonitorItemConfig item, bool isTaskbarMode)
        {
            this.Config = item;
            this._isTaskbarMode = isTaskbarMode;
            this.Dock = DockStyle.Top;
            this.Height = MonitorLayout.H_ROW;
            this.BackColor = Color.White;


            _lblId = new Label
            {
                Text = item.Key,
                Location = new Point(MonitorLayout.X_COL1, UIUtils.S(14)),
                Size = new Size(UIUtils.S(110), UIUtils.S(20)),
                AutoEllipsis = true,
                ForeColor = UIColors.TextSub,
                Font = UIFonts.Regular(8F)
            };



            string labelResolved = MetricLabelResolver.ResolveLabel(item);

            string defName = LanguageManager.T(UIUtils.Intern("Items." + item.Key));
            string valName = !string.IsNullOrEmpty(labelResolved) ? labelResolved : defName;

            _lblName = new Label
            {
                Text = valName,
                Location = new Point(MonitorLayout.X_COL1, UIUtils.S(14)),
                Size = new Size(UIUtils.S(110), UIUtils.S(20)),
                AutoEllipsis = true,

                ForeColor = UIColors.TextSub,
                Font = UIFonts.Regular(8F),
                Visible = false
            };

            // 3. Name Input
            _inputName = new LiteUnderlineInput(valName, "", "", 100, UIColors.TextMain)
            { Location = new Point(MonitorLayout.X_COL2, UIUtils.S(8)) };

            // 4. Short Input

            string shortResolved = MetricLabelResolver.ResolveShortLabel(item);

            string defShortKey = UIUtils.Intern("Short." + item.Key);
            string defShort = LanguageManager.T(defShortKey);
            if (defShort.StartsWith("Short.")) defShort = item.Key.Split('.')[1];

            string valShort = !string.IsNullOrEmpty(shortResolved) ? shortResolved : defShort;

            _inputShort = new LiteUnderlineInput(valShort, "", "", 80, UIColors.TextMain)
            { Location = new Point(MonitorLayout.X_COL2, UIUtils.S(8)), Visible = false };




            var unitCtx = isTaskbarMode ? MetricUtils.UnitContext.SettingsTaskbar : MetricUtils.UnitContext.SettingsPanel;
            string defUnit = MetricUtils.GetUnitStr(item.Key, 0, unitCtx);


            string userConfig = isTaskbarMode ? item.UnitTaskbar : item.UnitPanel;



            string displayUnit;
            if (userConfig == null) displayUnit = defUnit;
            else if (userConfig == "") displayUnit = " ";
            else displayUnit = userConfig;


            _inputUnit = new LiteUnderlineInput(displayUnit, "", "", 50, UIColors.TextSub)
            { Location = new Point(MonitorLayout.X_COL_UNIT, UIUtils.S(8)) };
            _inputUnit.Inner.Font = UIFonts.Regular(8F);

            // 6. Checkboxes
            _chkPanel = new LiteCheck(item.VisibleInPanel, LanguageManager.T("Menu.MainForm"))
            { Location = new Point(MonitorLayout.X_COL3, UIUtils.S(10)) };

            _chkTaskbar = new LiteCheck(item.VisibleInTaskbar, LanguageManager.T("Menu.Taskbar"))
            { Location = new Point(MonitorLayout.X_COL3, UIUtils.S(10)), Visible = false };

            // 7. Sort Buttons
            _btnUp = new LiteSortBtn("▲") { Location = new Point(MonitorLayout.X_COL4, UIUtils.S(10)) };
            _btnDown = new LiteSortBtn("▼") { Location = new Point(MonitorLayout.X_COL4 + UIUtils.S(36), UIUtils.S(10)) };

            _btnUp.Click += (s, e) => MoveUp?.Invoke(this, EventArgs.Empty);
            _btnDown.Click += (s, e) => MoveDown?.Invoke(this, EventArgs.Empty);

            this.Controls.AddRange(new Control[] {
                _lblId, _lblName,
                _inputName, _inputShort, _inputUnit,
                _chkPanel, _chkTaskbar,
                _btnUp, _btnDown
            });


            ApplyModeVisibility();
        }


        private void ApplyModeVisibility()
        {
            if (_isTaskbarMode)
            {
                _lblId.Visible = false; _lblName.Visible = true;
                _inputName.Visible = false; _inputShort.Visible = true;
                _chkPanel.Visible = false; _chkTaskbar.Visible = true;
            }
            else
            {
                _lblId.Visible = true; _lblName.Visible = false;
                _inputName.Visible = true; _inputShort.Visible = false;
                _chkPanel.Visible = true; _chkTaskbar.Visible = false;
            }
        }


        public void SetPanelChecked(bool check)
        {
            _chkPanel.Checked = check;
        }

        public void SetMode(bool isTaskbarMode)
        {

            if (_isTaskbarMode == isTaskbarMode) return;

            _isTaskbarMode = isTaskbarMode;




            var unitCtx = isTaskbarMode ? MetricUtils.UnitContext.SettingsTaskbar : MetricUtils.UnitContext.SettingsPanel;
            string defUnit = MetricUtils.GetUnitStr(Config.Key, 0, unitCtx);
            string userConfig = isTaskbarMode ? Config.UnitTaskbar : Config.UnitPanel;



            string display = (userConfig == null) ? defUnit : (userConfig == "" ? " " : userConfig);
            _inputUnit.Inner.Text = display;

            ApplyModeVisibility();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var p = new Pen(UIColors.Border))
                e.Graphics.DrawLine(p, MonitorLayout.X_COL1, Height - 1, Width - UIUtils.S(20), Height - 1);
        }

        public void SyncToConfig()
        {
            // Name
            string valName = _inputName.Inner.Text;
            string originalName = LanguageManager.GetOriginal(UIUtils.Intern("Items." + Config.Key));

            // [Fix] Handle untranslated plugin keys (e.g. DASH.UniversalAPI.0.val)
            // If GetOriginal returns the full key (fallback), try to extract the last part as the field name
            if (Config.Key.StartsWith("DASH.") && originalName.Contains("DASH."))
            {
                int lastDot = originalName.LastIndexOf('.');
                if (lastDot >= 0 && lastDot < originalName.Length - 1)
                    originalName = originalName.Substring(lastDot + 1);
            }


            if (valName.Length > 0 && string.IsNullOrWhiteSpace(valName))
            {
                 valName = " ";

                 if (_inputName.Inner.Text != valName) _inputName.Inner.Text = valName;
            }
            else
            {

                string trimmed = valName.Trim();
                if (trimmed != valName)
                {
                    valName = trimmed;
                    _inputName.Inner.Text = valName;
                }
            }

            // [Improvement] Check against current runtime dynamic label as well
            string currentDynamicLabel = InfoService.Instance.GetValue("PROP.Label." + Config.Key);
            if (string.IsNullOrEmpty(currentDynamicLabel)) currentDynamicLabel = Config.DynamicLabel;



            if (valName != " " && (string.Equals(valName, originalName, StringComparison.OrdinalIgnoreCase) || valName == currentDynamicLabel))
                Config.UserLabel = "";
            else
                Config.UserLabel = valName;

            // Short (TaskbarLabel)

            string rawShort = _inputShort.Inner.Text;
            string valShort;

            // Handle space logic for short label
            if (rawShort.Length > 0 && string.IsNullOrWhiteSpace(rawShort))
            {
                valShort = " ";
            }
            else
            {
                valShort = rawShort.Trim();
            }


            string defShortKey = UIUtils.Intern("Short." + Config.Key);
            // [Fix] Must use GetOriginal to ignore current user overrides, otherwise it will toggle back to default
            string defShort = LanguageManager.GetOriginal(defShortKey);


            string currentDynamicShort = InfoService.Instance.GetValue("PROP.ShortLabel." + Config.Key);
            if (string.IsNullOrEmpty(currentDynamicShort)) currentDynamicShort = Config.DynamicTaskbarLabel;

            if (valShort == "")
            {
                Config.TaskbarLabel = "";
            }
            else if (valShort == " ")
            {
                Config.TaskbarLabel = " ";
            }
            else
            {

                if (valShort == defShort || valShort == currentDynamicShort)
                    Config.TaskbarLabel = "";
                else
                    Config.TaskbarLabel = valShort;
            }






            string rawUnit = _inputUnit.Inner.Text;



            var unitCtx = _isTaskbarMode ? MetricUtils.UnitContext.SettingsTaskbar : MetricUtils.UnitContext.SettingsPanel;
            string defUnit = MetricUtils.GetUnitStr(Config.Key, 0, unitCtx);
            string finalVal;

            if (string.IsNullOrEmpty(rawUnit))
            {

                finalVal = null;
            }
            else if (string.IsNullOrWhiteSpace(rawUnit))
            {


                finalVal = "";
            }
            else
            {
                string val = rawUnit;




                if (string.Equals(val, defUnit, StringComparison.Ordinal))
                    finalVal = null;
                else
                    finalVal = val;
            }

            if (_isTaskbarMode) Config.UnitTaskbar = finalVal;
            else Config.UnitPanel = finalVal;

            Config.VisibleInPanel = _chkPanel.Checked;
            Config.VisibleInTaskbar = _chkTaskbar.Checked;
        }
    }

    public class MonitorGroupHeader : Panel
    {
        public string GroupKey { get; private set; }
        public LiteUnderlineInput InputAlias { get; private set; }
        private LiteCheck _chkAll;
        public event EventHandler MoveUp;
        public event EventHandler MoveDown;
        public event EventHandler<bool> ToggleGroup;

        public MonitorGroupHeader(string groupKey, string alias)
        {
            this.GroupKey = groupKey;
            this.Dock = DockStyle.Top;
            this.Height = UIUtils.S(45);
            this.BackColor = UIColors.GroupHeader;

            var lblId = new Label {
                Text = groupKey,
                Location = new Point(MonitorLayout.X_COL1, UIUtils.S(12)),
                AutoSize = true,
                Font = UIFonts.Bold(9F),
                ForeColor = Color.Gray
            };

            string defGName = LanguageManager.GetOriginal("Groups." + groupKey);
            if (defGName.StartsWith("Groups.")) defGName = groupKey;

            InputAlias = new LiteUnderlineInput(string.IsNullOrEmpty(alias) ? defGName : alias, "", "", 100)
            { Location = new Point(MonitorLayout.X_COL2, UIUtils.S(8)) };
            InputAlias.SetBg(UIColors.GroupHeader);
            InputAlias.Inner.Font = UIFonts.Bold(9F);


            _chkAll = new LiteCheck(true, "")
            {
                Location = new Point(MonitorLayout.X_COL3, UIUtils.S(12)),

            };

            _chkAll.Click += (s, e) => ToggleGroup?.Invoke(this, _chkAll.Checked);

            var btnUp = new LiteSortBtn("▲") { Location = new Point(MonitorLayout.X_COL4, UIUtils.S(10)) };
            var btnDown = new LiteSortBtn("▼") { Location = new Point(MonitorLayout.X_COL4 + UIUtils.S(36), UIUtils.S(10)) };

            btnUp.Click += (s, e) => MoveUp?.Invoke(this, EventArgs.Empty);
            btnDown.Click += (s, e) => MoveDown?.Invoke(this, EventArgs.Empty);

            this.Controls.AddRange(new Control[] { lblId, InputAlias, _chkAll, btnUp, btnDown });
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using(var p = new Pen(UIColors.Border))
                e.Graphics.DrawLine(p, 0, Height-1, Width, Height-1);
        }
    }
}
