using System;
using System.Collections.Generic;

namespace PCMonitoring.src.Core
{
    /// <summary>
    /// String interning helpers used by core model code.
    /// GDI+ helpers were removed during the WPF migration.
    /// </summary>
    public static class UIUtils
    {
        private static readonly Dictionary<string, string> _stringPool = new(StringComparer.Ordinal);
        private static readonly object _poolLock = new object();

        public static string Intern(string? str)
        {
            if (string.IsNullOrEmpty(str)) return string.Empty;
            lock (_poolLock)
            {
                if (_stringPool.TryGetValue(str, out var pooled)) return pooled;
                _stringPool[str] = str;
                return str;
            }
        }

        public static void ClearStringPool()
        {
            lock (_poolLock) _stringPool.Clear();
        }
    }
}
