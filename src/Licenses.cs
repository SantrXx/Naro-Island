using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Naro
{
    internal sealed partial class PreferencesWindow
    {
        private StackPanel LicensePage()
        {
            var summary = Ui.Hint(L.T("license.summary"));
            summary.TextWrapping = TextWrapping.Wrap;
            var text = new TextBox { IsReadOnly = true, Height = 248, TextWrapping = TextWrapping.Wrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, AcceptsReturn = true };
            var files = new ComboBox { ItemsSource = new[] { "LICENSE.txt", "THIRD_PARTY_NOTICES.md",
                "TinyASR.LICENSE","Silero.LICENSE","RustStd.NOTICES","UnitsNet.LICENSE", "FuzzySharp.LICENSE", "NAudio.LICENSE", "ZXing.LICENSE", "PresentMon.LICENSE", "PresentMon.NOTICES" } };
            files.SelectionChanged += (s,e) => {
                var path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, (string)files.SelectedItem);
                try { text.Text = File.ReadAllText(path); }
                catch (Exception ex) { text.Text = ex.Message; }
                text.ScrollToHome();
            };
            files.SelectedIndex = 0;
            return Section("Naro " + Program.Version + "   ·   © 2026 AlexG",
                Ui.Text("GPL-3.0-only",14,"AccentInk",true), summary, Field(L.T("licenses"),files), text);
        }
    }
}
