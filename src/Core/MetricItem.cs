using System;
using System.Linq;
using PCMonitoring.src.Core;
using PCMonitoring.src.SystemServices.InfoService; // [New] For Plugin Color Override
using MediaColor = System.Windows.Media.Color;

namespace PCMonitoring
{
    public enum MetricRenderStyle
    {
        StandardBar,
        TwoColumn,
        TextOnly
    }

    public class MetricItem
    {

        public MonitorItemConfig BoundConfig { get; set; } = null!;

        private string _key = "";


        private string? _dashColorKey;
        private const string PluginPrefix = "DASH.";

        public string Key
        {
            get => _key;
            set
            {
                _key = UIUtils.Intern(value);


                if (_key.StartsWith(PluginPrefix, StringComparison.OrdinalIgnoreCase))
                {


                    _dashColorKey = UIUtils.Intern(string.Concat(_key.AsSpan(PluginPrefix.Length), ".Color".AsSpan()));
                }
                else
                {
                    _dashColorKey = null;
                }
            }
        }

        private string _label = "";
        public string Label
        {
            get
            {

                string labelResolved = MetricLabelResolver.ResolveLabel(BoundConfig);
                if (!string.IsNullOrEmpty(labelResolved)) return labelResolved;

                return _label;
            }
            set => _label = UIUtils.Intern(value);
        }

        private string _shortLabel = "";
        public string ShortLabel
        {
            get
            {

                string shortResolved = MetricLabelResolver.ResolveShortLabel(BoundConfig);
                if (!string.IsNullOrEmpty(shortResolved)) return shortResolved;

                return _shortLabel;
            }
            set => _shortLabel = UIUtils.Intern(value);
        }

        public float? Value { get; set; } = null;
        public float DisplayValue { get; set; } = 0f;
        public string TextValue { get; set; } = null!;

        // =============================

        // =============================
        private float _cachedDisplayValue = -99999f;
        private (bool Ac, bool Charging) _cachedPowerState = (false, false);
        private string _cachedNormalText = "";
        private string _cachedHorizontalText = "";


        public string CachedValueText { get; private set; } = "";
        public string CachedUnitText { get; private set; } = "";
        public bool HasCustomUnit { get; private set; } = false;


        public int CachedColorState { get; private set; } = 0;
        public double CachedPercent { get; private set; } = 0.0;

        public MediaColor GetTextColor(Theme t)
        {
            if (CachedColorState == MetricUtils.STATE_CRIT) return ThemeManager.ParseColor(t.Color.ValueCrit);
            if (CachedColorState == MetricUtils.STATE_WARN) return ThemeManager.ParseColor(t.Color.ValueWarn);
            return ThemeManager.ParseColor(t.Color.ValueSafe);
        }

        public string GetFormattedText(bool isHorizontal)
        {
            // [Debug & Fix] 1. Always update color state for Plugin Items FIRST
            if (_dashColorKey != null) // Use cached check
            {
                string colorVal = InfoService.Instance.GetValue(_dashColorKey);

                if (!string.IsNullOrEmpty(colorVal))
                {
                    if (int.TryParse(colorVal, out int state))
                    {
                        CachedColorState = state;
                    }
                }
                else
                {
                    CachedColorState = 0; // Default Safe if no color override
                }
            }

            // 2. Load Config (Optimized)
            var cfg = BoundConfig;
            if (cfg == null)
            {
                 // Fallback: This should rarely happen if initialized correctly
                 cfg = Settings.Load().MonitorItems.FirstOrDefault(x => x.Key == Key);
            }

            string? userFormat = isHorizontal ? cfg?.UnitTaskbar : cfg?.UnitPanel;
            HasCustomUnit = !string.IsNullOrEmpty(userFormat);

            // 3. Return TextValue (Plugin/Dashboard items)
           if (TextValue != null)
            {


                var ctx = isHorizontal ? MetricUtils.UnitContext.Taskbar : MetricUtils.UnitContext.Panel;
                string defUnit = MetricUtils.GetUnitStr(Key, null, ctx);


                string finalUnit = MetricUtils.GetDisplayUnit(Key, defUnit, userFormat);


                if (!string.IsNullOrEmpty(finalUnit) && !TextValue.EndsWith(finalUnit))
                {
                    return TextValue + finalUnit;
                }

                return TextValue;
            }

            // 4. Numeric Value Processing (Hardware items)

            bool isBat = Key.StartsWith("BAT", StringComparison.OrdinalIgnoreCase);
            var currentPower = MetricUtils.GetPowerStatus();
            bool powerChanged = isBat && (_cachedPowerState != currentPower);






            if (Math.Abs(DisplayValue - _cachedDisplayValue) > 0.005f || powerChanged)
            {
                _cachedDisplayValue = DisplayValue;
                if (isBat) _cachedPowerState = currentPower;




                string? userFmtPanel = cfg?.UnitPanel;
                string valNormal = MetricUtils.GetValueStr(Key, DisplayValue, false, userFmtPanel);
                string unitNormal = MetricUtils.GetUnitStr(Key, DisplayValue, MetricUtils.UnitContext.Panel);

                string finalUnitPanel = MetricUtils.GetDisplayUnit(Key, unitNormal, userFmtPanel);
                _cachedNormalText = valNormal + finalUnitPanel;



                string? userFmtTaskbar = cfg?.UnitTaskbar;
                bool hasCustomTaskbar = !string.IsNullOrEmpty(userFmtTaskbar);



                bool compact = !hasCustomTaskbar;

                string valTaskbar = MetricUtils.GetValueStr(Key, DisplayValue, compact, userFmtTaskbar);
                string unitTaskbar = MetricUtils.GetUnitStr(Key, DisplayValue, MetricUtils.UnitContext.Taskbar);

                string finalUnitTaskbar = MetricUtils.GetDisplayUnit(Key, unitTaskbar, userFmtTaskbar);
                _cachedHorizontalText = valTaskbar + finalUnitTaskbar;


                if (isHorizontal)
                {
                    CachedValueText = valTaskbar;
                    CachedUnitText = finalUnitTaskbar;
                    HasCustomUnit = hasCustomTaskbar;
                }
                else
                {
                    CachedValueText = valNormal;
                    CachedUnitText = finalUnitPanel;
                    HasCustomUnit = !string.IsNullOrEmpty(userFmtPanel);
                }

                // Only calculate color if NOT a plugin item (already handled above)
                if (!Key.StartsWith("DASH."))
                {
                    CachedColorState = MetricUtils.GetState(Key, DisplayValue);
                }

                CachedPercent = MetricUtils.GetProgressValue(Key, DisplayValue);
            }
            return isHorizontal ? _cachedHorizontalText : _cachedNormalText;
        }

        public MetricRenderStyle Style { get; set; } = MetricRenderStyle.StandardBar;

        /// <summary>
        /// Drops cached formatted value/color state so changed units, thresholds or display modes
        /// are applied on the next GetFormattedText call even if the raw value did not change.
        /// </summary>
        public void InvalidateFormatCache()
        {
            _cachedDisplayValue = -99999f;
            _cachedNormalText = "";
            _cachedHorizontalText = "";
            _cachedPowerState = (false, false);
        }

        public void TickSmooth(double speed)
        {
            if (!Value.HasValue) return;
            float target = Value.Value;
            float diff = Math.Abs(target - DisplayValue);


            if (diff < 0.05f)
            {
                DisplayValue = target;
                return;
            }


            if (diff > 15f || speed >= 0.9) DisplayValue = target;
            else DisplayValue += (float)((target - DisplayValue) * speed);
        }
    }
}
