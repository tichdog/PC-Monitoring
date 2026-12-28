using System;
using System.Text;
using LibreHardwareMonitor.Hardware;

namespace PCMonitoring.src.Core
{
    public static class DeviceKeys
    {
        public static string GetToken(IHardware hw)
        {
            string raw = hw?.Identifier?.ToString() ?? hw?.Name ?? "";
            var sb = new StringBuilder(raw.Length);
            bool lastDash = false;
            foreach (char c in raw.ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(c))
                {
                    sb.Append(c);
                    lastDash = false;
                }
                else if (!lastDash)
                {
                    sb.Append('-');
                    lastDash = true;
                }
            }
            string token = sb.ToString().Trim('-');
            if (string.IsNullOrEmpty(token)) token = (hw?.HardwareType.ToString().ToLowerInvariant() ?? "dev") + "-0";
            if (!token.Contains('-')) token += "-0";
            return token;
        }

        public static string MakeLookupKey(string prefix, string token) => prefix + ":" + token;

        public static bool IsAnyDeviceKey(string? key) => TryParse(key, out _, out _, out _, out _);

        public static bool IsDeviceKey(string? key, string prefix)
        {
            return TryParse(key, out string p, out _, out _, out _) &&
                   p.Equals(prefix, StringComparison.OrdinalIgnoreCase);
        }

        public static bool TryParse(string? key, out string prefix, out string token, out string metric)
        {
            return TryParse(key, out prefix, out token, out metric, out _);
        }

        public static bool TryParse(string? key, out string prefix, out string token, out string metric, out int metricIndex)
        {
            prefix = token = metric = "";
            metricIndex = -1;
            if (string.IsNullOrEmpty(key)) return false;
            string[] parts = key.Split('.');
            if (parts.Length != 3) return false;
            string p = parts[0];
            if (!p.Equals("GPU", StringComparison.OrdinalIgnoreCase) &&
                !p.Equals("DISK", StringComparison.OrdinalIgnoreCase) &&
                !p.Equals("CPU", StringComparison.OrdinalIgnoreCase) &&
                !p.Equals("NET", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            string t = parts[1];
            if (string.IsNullOrEmpty(t) || !t.Contains('-')) return false;
            string m = parts[2];
            if (string.IsNullOrEmpty(m)) return false;
            prefix = p;
            token = t;
            metric = m;
            return true;
        }
    }
}
