using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using PCMonitoring.src.Core;

namespace PCMonitoring.ThemeEditor
{
    /// <summary>

    /// </summary>
    public static class ThemeFileService
    {
        /// <summary>

        /// </summary>
        private static string Dir => ThemeManager.ThemeDir;

        /// <summary>

        /// </summary>
        public static List<string> ListThemes()
        {
            if (!Directory.Exists(Dir))
                Directory.CreateDirectory(Dir);

            var list = new List<string>();

            foreach (var f in Directory.GetFiles(Dir, "*.json"))
                list.Add(Path.GetFileNameWithoutExtension(f));

            list.Sort();
            return list;
        }

        /// <summary>

        /// </summary>
        public static Theme LoadTheme(string name)
        {
            string path = Path.Combine(Dir, name + ".json");

            if (!File.Exists(path))
                throw new FileNotFoundException($"Тема не найдена: {path}");

            string json = File.ReadAllText(path);

            var theme = JsonSerializer.Deserialize<Theme>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                AllowTrailingCommas = true,
            });

            if (theme == null)
                throw new Exception($"Не удалось разобрать JSON темы: {name}");

            theme.Layout ??= new LayoutConfig();
            theme.Font ??= new FontConfig();
            theme.Color ??= new ColorConfig();
            theme.Thresholds ??= new ThresholdConfig();
            theme.Skin ??= new SkinConfig();
            return theme;
        }

        /// <summary>

        /// </summary>
        public static void SaveTheme(string name, Theme theme)
        {
            string path = Path.Combine(Dir, name + ".json");
            string json = JsonSerializer.Serialize(theme, new JsonSerializerOptions
            {
                WriteIndented = true
            });

            SafeWrite(path, json);
        }

        /// <summary>

        /// </summary>
        public static void CreateTheme(string name)
        {
            string path = Path.Combine(Dir, name + ".json");

            if (File.Exists(path))
                throw new Exception("Тема уже существует: " + name);


            string template = Path.Combine(Dir, "DarkFlat_Classic.json");

            if (File.Exists(template))
                File.Copy(template, path);
            else
                File.WriteAllText(path, "{}");
        }

        /// <summary>

        /// </summary>
        public static void DuplicateTheme(string src, string dst)
        {
            string srcPath = Path.Combine(Dir, src + ".json");
            string dstPath = Path.Combine(Dir, dst + ".json");

            if (!File.Exists(srcPath))
                throw new FileNotFoundException("Исходная тема отсутствует: " + src);

            if (File.Exists(dstPath))
                throw new Exception("Целевая тема уже существует: " + dst);

            File.Copy(srcPath, dstPath);
        }

        /// <summary>

        /// </summary>
        public static void RenameTheme(string src, string dst)
        {
            string srcPath = Path.Combine(Dir, src + ".json");
            string dstPath = Path.Combine(Dir, dst + ".json");

            if (!File.Exists(srcPath))
                throw new FileNotFoundException("Исходная тема отсутствует: " + src);

            if (File.Exists(dstPath))
                throw new Exception("Целевая тема уже существует: " + dst);

            File.Move(srcPath, dstPath);
        }

        /// <summary>

        /// </summary>
        public static void DeleteTheme(string name)
        {
            string path = Path.Combine(Dir, name + ".json");
            if (File.Exists(path))
                File.Delete(path);
        }

        /// <summary>

        /// </summary>
        private static void SafeWrite(string path, string content)
        {
            string tmp = path + ".tmp";

            File.WriteAllText(tmp, content);
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);

            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }
}
