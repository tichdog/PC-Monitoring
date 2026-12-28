using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace PCMonitoring.src.Core
{
    public static class LanguageManager
    {
        public static string CurrentLang { get; private set; } = "ru";
        private static Dictionary<string, string> _texts = new();


        private static Dictionary<string, string> _overrides = new();

        private static string LangDir
        {
            get
            {
                var dir = Path.Combine(AppContext.BaseDirectory, "resources/lang");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static void Load(string langCode)
        {


            if (string.Equals(CurrentLang, langCode, StringComparison.OrdinalIgnoreCase) && _texts.Count > 0)
            {
                return;
            }

            try
            {
                var path = Path.Combine(LangDir, $"{langCode}.json");
                if (!File.Exists(path))
                {
                    Console.WriteLine($"[LanguageManager] Missing lang file: {langCode}.json");
                    if (!string.Equals(langCode, "ru", StringComparison.OrdinalIgnoreCase)) Load("ru");
                    return;
                }
                var json = File.ReadAllText(path);
                using var doc = JsonDocument.Parse(json);
                _texts = Flatten(doc.RootElement);
                CurrentLang = langCode;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[LanguageManager] Load failed: {ex.Message}");
            }
        }


        public static void SetOverride(string key, string value)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (string.IsNullOrEmpty(value))
            {
                if (_overrides.ContainsKey(key)) _overrides.Remove(key);
            }
            else
            {
                _overrides[key] = value;
            }
        }

        public static void ClearOverrides() => _overrides.Clear();


        public static string GetOriginal(string key)
        {

            if (_texts.TryGetValue(key, out var val)) return val;


            int dot = key.IndexOf('.');
            return dot >= 0 ? key[(dot + 1)..] : key;
        }
        public static string T(string key)
        {

            if (_overrides.TryGetValue(key, out var overrideVal)) return UIUtils.Intern(overrideVal);


            return UIUtils.Intern(GetOriginal(key));
        }


        private static Dictionary<string, string> Flatten(JsonElement element, string prefix = "")
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var prop in element.EnumerateObject())
            {

                string fullKey = string.IsNullOrEmpty(prefix) ? prop.Name : $"{prefix}.{prop.Name}";
                if (prop.Value.ValueKind == JsonValueKind.Object)
                {
                    foreach (var kv in Flatten(prop.Value, fullKey))
                        dict[kv.Key] = kv.Value;
                }
                else
                {
                    dict[UIUtils.Intern(fullKey)] = prop.Value.GetString() ?? "";
                }
            }
            return dict;
        }
    }
}