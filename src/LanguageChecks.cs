using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        internal static int ProbeLanguage(string profile, string expected)
        {
            var app = Program.StartApplication();
            int exit = 1;
            app.Startup += (s,e) =>
            {
                using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
                {
                    var window = new NaroWindow(signal, true, profile);
                    try
                    {
                        window.Show();window.Expand(false);window.UpdateLayout();
                        string overview = expected == "en" ? "Overview" : "Обзор";
                        exit = L.Language == expected && FindUi<Button>(window.tabs, overview) != null ? 0 : 1;
                    }
                    finally { window.CloseTestWindow(); }
                }
                app.Shutdown(exit);
            };
            return app.Run();
        }

        internal static async Task CheckLanguages(string directory, StringBuilder report)
        {
            string root = Path.Combine(directory, "locale-profile");
            var store = new Store(root);
            File.WriteAllText(store.FileAt("settings.json"), "{\"Width\":440,\"Animate\":false,\"StartWithWindows\":false}");
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
            {
                foreach (string expected in new[] { "ru", "en", "ru", "ru" })
                {
                    var window = new NaroWindow(signal, true, root);
                    try
                    {
                        window.Show();
                        await window.CheckLanguageWindow(directory, expected, report, expected == "en" ? "ru" : "en");
                    }
                    finally { window.CloseTestWindow(); }
                    if (expected == "ru" && File.Exists(store.FileAt("finished")))
                    {
                        var invalid = store.Read<Settings>("settings.json");
                        invalid.InterfaceLanguage = "unsupported";
                        store.Write("settings.json", invalid);
                        string path = store.FileAt("settings.json");
                        File.WriteAllText(path, File.ReadAllText(path).Replace("\"unsupported\"", "{\"broken\":true}"));
                    }
                    if (expected == "en") File.WriteAllText(store.FileAt("finished"), "");
                }
            }
        }

        private void CheckLocalizedConfirmation(string directory, bool english, StringBuilder report)
        {
            bool found = false;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                var dialog = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.Owner == this && w.IsVisible);
                if (dialog == null) return;
                var cancel = FindUi<Button>(dialog, english ? "No" : "Нет");
                found = cancel != null && FindUi<Button>(dialog, english ? "Yes" : "Да") != null;
                if (english) WriteUi(Path.Combine(directory, "en-confirm.png"), (FrameworkElement)dialog.Content);
                dialog.DialogResult = false;
            }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            SelfTest.Assert(!Confirm(L.T("clear.the.event.log")) && found,
                "Localized confirmation can be canceled " + L.Language, report);
        }

        private async Task CheckLanguageWindow(string directory, string expected, StringBuilder report, string next)
        {
            bool english = expected == "en";
            SelfTest.Assert(L.Language == expected && settings.Width == 440, "Read language and legacy width " + expected, report);
            Expand(true);
            foreach (var page in new[] { "home", "capture", "system", "work" })
            {
                Navigate(page, null);
                UpdateLayout();
                if (english) WriteUi(Path.Combine(directory, "en-" + page + ".png"));
            }
            string tabText = english ? "Overview" : "Обзор";
            SelfTest.Assert(FindUi<Button>(tabs, tabText) != null &&
                tray.ContextMenuStrip.Items[0].Text == (english ? "Open Naro" : "Открыть Naro"),
                "Localized tabs and tray menu " + expected, report);
            ToggleFinder();queryBox.Text = "2490*0,85";
            SelfTest.Assert(QuickQuery.Calculate(queryBox.Text) == (english ? "2116.5" : "2116,5") &&
                QuickQuery.Command("/таймер 25 мин") == "timer 1500", "Localized calculation and stable command " + expected, report);
            UpdateLayout();
            if (english) WriteUi(Path.Combine(directory, "en-search.png"), maxHeight: 250);
            CloseFinder(false);
            CheckLocalizedConfirmation(directory, english, report);
            EnqueueNotice("timer", L.T("time.is.up"));
            AdvanceNotices(DateTime.Now);UpdateLayout();
            SelfTest.Assert(activeNotice.Alarm && noticeTitle.Text == (english ? "Timer" : "Таймер"), "Localized alarm " + expected, report);
            if (english) WriteUi(Path.Combine(directory, "en-notification.png"), maxHeight: 145);
            noticeAction.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            AdvanceNotices(DateTime.Now);
            SelfTest.Assert(currentPage=="work" && workPage=="time","Notification opens timer "+expected,report);
            if (english)
            {
                await SelfTest.CheckScreen(directory, report, this, true);
                if (!IsVisible) Show();
                AdvanceNotices(DateTime.Now); UpdateLayout();
                SelfTest.Assert(noticeTitle.Text == "Screenshot" && shotTools.IsVisible, "English screen capture notification and actions", report);
                WriteUi(Path.Combine(directory, "en-screenshot.png"), maxHeight: 145);
                DismissNotice();AdvanceNotices(DateTime.Now);
            }

            var dialog = new PreferencesWindow(this, settings, profiles);
            var outcome = new TaskCompletionSource<Settings>();
            dialog.TryApply = value => outcome.TrySetResult(value);
            dialog.ContentRendered += (s,e) =>
            {
                try
                {
                    var language = FindUi<ComboBox>(dialog, L.T("interface.language"));
                    SelfTest.Assert(language.SelectedValue as string == expected &&
                        language.Items.Cast<SettingOption>().Select(v => v.Label).SequenceEqual(new[] { "Русский", "English" }),
                        "Language options retain native names " + expected, report);
                    if (english) WriteUi(Path.Combine(directory, "en-settings.png"), (FrameworkElement)dialog.Content);
                    foreach(string section in new[]{"capture","dictation","tools","appearance"}){
                        dialog.ShowCategory(section);dialog.UpdateLayout();
                        WriteUi(Path.Combine(directory,expected+"-settings-"+section+".png"),(FrameworkElement)dialog.Content);
                    }
                    dialog.ShowCategory("general");dialog.UpdateLayout();
                    language.SelectedValue = next;
                    FindUi<Button>(dialog, L.T("save.settings")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if (!outcome.Task.IsCompleted) throw new InvalidOperationException("Language choice could not be saved");
                }
                catch (Exception ex) { outcome.TrySetException(ex); }
                finally { if (dialog.IsVisible) dialog.Close(); }
            };
            dialog.ShowDialog();
            var changed = await outcome.Task;
            store.Write("settings.json", changed);
            if (!File.Exists(Path.Combine(directory, "restart-" + next + ".json")))
                File.Copy(store.FileAt("settings.json"), Path.Combine(directory, "restart-" + next + ".json"));
            SelfTest.Assert(store.Read<Settings>("settings.json").InterfaceLanguage == next && L.Language == expected,
                "Language persists without changing the open session " + next, report);
        }
    }
}
