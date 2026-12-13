using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Web.Script.Serialization;
using System.Windows.Markup;

namespace Naro
{
    internal static class L
    {
        private static readonly Dictionary<string, Dictionary<string, string>> resources = Load();
        internal static string Language { get; private set; }
        static L() { Use("ru"); }
        internal static bool English { get { return Language == "en"; } }
        internal static CultureInfo Culture { get { return CultureInfo.GetCultureInfo(English ? "en-US" : "ru-RU"); } }
        internal static string Normalize(string language) { return language == "en" ? "en" : "ru"; }
        internal static void Use(string language)
        {
            Language = Normalize(language);
            if (System.Windows.Application.Current != null)
                System.Windows.Application.Current.Resources["Naro.Text.selected.option"] = T("selected.option");
        }

        private static Dictionary<string, Dictionary<string, string>> Load()
        {
            using (var stream = typeof(L).Assembly.GetManifestResourceStream("Naro.Strings.json"))
            using (var reader = new StreamReader(stream))
                return new JavaScriptSerializer().Deserialize<Dictionary<string, Dictionary<string, string>>>(reader.ReadToEnd());
        }

        public static string T(string key, params object[] args)
        {
            var template = resources[key][Language];
            return args.Length == 0 ? template : string.Format(Culture, template, args);
        }

        // Adapters for older settings and events, whose serialized values use Russian labels.
        internal static string LegacyKey(string value)
        {
            foreach (var item in resources)
                if (item.Value["ru"] == value) return item.Key;
            return value;
        }

        internal static string Label(string key)
        {
            key = LegacyKey(key);
            return key != null && resources.ContainsKey(key) ? T(key) : key;
        }

        internal static string LegacyLabel(string value)
        {
            if (!English || string.IsNullOrEmpty(value)) return value;
            string key = LegacyKey(value);
            return resources.ContainsKey(key) ? T(key) : value;
        }
    }

    [MarkupExtensionReturnType(typeof(string))]
    public sealed class LocalText : MarkupExtension
    {
        public LocalText() { }
        public LocalText(string key) { Key = key; }
        public string Key { get; set; }
        public override object ProvideValue(IServiceProvider provider) { return new System.Windows.DynamicResourceExtension("Naro.Text." + Key).ProvideValue(provider); }
    }

    internal sealed class SettingOption
    {
        public SettingOption(string value, string label) { Value = value; Label = label; }
        public string Value { get; private set; }
        public string Label { get; private set; }
        public override string ToString() { return Label; }
    }
}
