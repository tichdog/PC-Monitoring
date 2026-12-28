using System;
using System.Windows.Markup;
using PCMonitoring.src.Core;

namespace PCMonitoring.src.UI.Wpf
{
    [MarkupExtensionReturnType(typeof(string))]
    public sealed class LocExtension : MarkupExtension
    {
        public string Key { get; set; } = "";

        public LocExtension() { }
        public LocExtension(string key) { Key = key; }

        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            return string.IsNullOrEmpty(Key) ? "" : LanguageManager.T(Key);
        }
    }
}
