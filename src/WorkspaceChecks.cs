using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Rectangle = System.Drawing.Rectangle;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private async Task CheckCaptureKeys(Rectangle area, StringBuilder report)
        {
            Action<bool,string> check = (ok,label) => SelfTest.Assert(ok,label,report);
            settings.Quiet = true;
            settings.RecordCursor = false;
            settings.Format = "AVI";
            string previous = capturePath;
            HotkeyAction("shotFull");
            for (int i = 0; i < 100 && capturing; i++) await Task.Delay(30);
            check(!capturing && capturePath != previous && File.Exists(capturePath) && !captureIsArea,
                "Full screenshot hotkey writes a new PNG without a picker");
            using (var picture = new System.Drawing.Bitmap(capturePath))
                check(picture.Size == area.Size, "Full screenshot covers the entire test display");

            lastArea = new Rectangle(area.X + 10, area.Y + 10, 112, 64);
            HotkeyAction("videoArea");
            AreaPicker picker = null;
            for (int i = 0; i < 100 && picker == null && capturing; i++)
            {
                await Task.Delay(25);
                picker = Application.Current.Windows.OfType<AreaPicker>().FirstOrDefault(w => w.IsLoaded);
            }
            check(picker != null && video == null, "Area recording hotkey opens the picker before recording");
            try
            {
                var key = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(picker), 0, Key.Space)
                    { RoutedEvent = Keyboard.KeyDownEvent };
                picker.RaiseEvent(key);
            }
            finally { if (picker.IsVisible) picker.Close(); }
            for (int i = 0; i < 100 && capturing; i++) await Task.Delay(25);
            check(video != null && !capturing, "Space reuses the last region");
            await Task.Delay(550);
            HotkeyAction("videoArea");
            for (int i = 0; i < 120 && video != null; i++) await Task.Delay(25);
            check(video == null && capturePath.EndsWith(".avi") && File.Exists(capturePath),
                "Second area recording hotkey finalizes a single AVI");
            byte[] movie = File.ReadAllBytes(capturePath);
            check(BitConverter.ToInt32(movie, 64) == 112 && BitConverter.ToInt32(movie, 68) == 64 &&
                BitConverter.ToInt32(movie, 48) > 0, "AVI dimensions match the selected region");
        }

        internal async Task CheckWorkspaceUpgrades(string directory, StringBuilder report)
        {
            Action<bool,string> check = (ok,label) => SelfTest.Assert(ok,label,report);
            Action<string> click = name => FindUi<Button>(content, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Func<string,TextBox> field = name => FindUi<TextBox>(content,name);
            var custom = new Settings();
            check(!custom.NotifyLayout,"Layout change notifications opt in on new profiles");
            custom.Hotkeys.Remove("shotFull");
            custom.Hotkeys.Remove("videoArea");
            custom.Hotkeys["voice"] = "shift+Ctrl+alt+s";
            custom.Hotkeys["shot"] = "";
            custom.CompleteHotkeys();
            check(custom.Hotkeys["shotFull"] == "" && custom.Hotkeys["shot"] == "" &&
                custom.Hotkeys["videoArea"] == "Ctrl+Alt+Shift+R" && custom.Hotkeys["voice"] == "shift+Ctrl+alt+s",
                "Shortcut upgrade preserves disabled keys and recognizes reordered modifier conflicts");
            uint mods, code;
            check(Platform.ParseHotkey(settings.Hotkeys["shotFull"],out mods,out code) && mods == 0x4007 && code == 83 &&
                Platform.ParseHotkey(settings.Hotkeys["videoArea"],out mods,out code) && mods == 0x4007 && code == 82,
                "Distinct non-repeating Shift shortcuts for full screenshots and region videos");
            check(AreaPicker.Constrain(new Point(80,60),new Point(-1,43),new Size(100,100),true) == new Rect(20,0,60,60) &&
                AreaPicker.Constrain(new Point(10,20),new Point(150,53),new Size(100,100),false) == new Rect(10,20,90,33),
                "Square selection, reversed drag and clipping at monitor edges");
            settings.Animate = true;
            Navigate("home", null);
            Navigate("capture", null);
            var panel = (UIElement)content.Content;
            check(panel.HasAnimatedProperties, "Tab change starts a panel transition");
            await Task.Delay(350);
            check(panel.Opacity == 1 && panel.RenderTransform.Value.IsIdentity, "Page transition returns to the exact layout");
            settings.Animate = false;
            SetStatus("");
            Tour(-1);UpdateLayout();
            WriteUi(Path.Combine(directory,"tour.png"));
            check(guide.IsVisible && tour==-1,"First launch invitation inside the panel");
            Action<string> tourClick=key=>FindUi<Button>(guide,L.T(key)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int step=0;step<9;step++){
                tourClick(step==0?"tour.start":"tour.next");
                check(tour==step && guide.IsVisible,"Tour step "+step);
                if(step==4){
                    tourClick("tour.back");
                    check(workPage=="clipboard" && tour==3,"Tour back returns to clipboard");
                    tourClick("tour.next");
                    check(workPage=="shelf" && tour==4,"Tour forward returns to shelf");
                }
            }
            tourClick("tour.end");
            check(!guide.IsVisible && File.Exists(store.FileAt("tour-v1.done")),"Finished tour persists");
            Tour(0);tourClick("tour.exit");
            check(!guide.IsVisible && tour==-2,"Replay and skip tour");
            pendingNotices.Clear();DismissNotice();AdvanceNotices(DateTime.Now);
            live=new NotchMessage{Kind="tiny.live",Text="Проверка"};
            AdvanceNotices(DateTime.Now);AdvanceNotices(DateTime.Now.AddMinutes(2));
            check(activeNotice==live && noticeText.Text==live.Text && noticeHost.IsVisible,"Live dictation stays visible");
            FindUi<Button>(noticeHost,L.T("ui.dismiss.notification")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            AdvanceNotices(DateTime.Now);AdvanceNotices(DateTime.Now);
            check(live==null && activeNotice==null && !noticeHost.IsVisible,"Closing live text suppresses subsequent redisplay");
            Navigate("home", null);
            data.Reminders.Clear();
            RefreshUpcoming();
            check(upcomingRow.Visibility==Visibility.Collapsed,"No empty upcoming card");
            StartPreset(25);
            check(upcomingRow.Visibility==Visibility.Visible && drawingClocks,"Overview timer draws on render frames");
            long firstDue = data.TimerDueUtc;
            StartPreset(10);
            check(firstDue == data.TimerDueUtc && homeTimerAction.Visibility == Visibility.Visible,
                "Quick timer presets protect a running countdown");
            ToggleActiveTimer();
            long paused = data.TimerRemainingTicks;
            ExtendTimer();
            check(data.TimerRemainingTicks == paused + TimeSpan.TicksPerMinute && data.TimerDueUtc == 0,
                "Extend a paused timer from Overview");
            ToggleActiveTimer();
            check(data.TimerDueUtc > 0 && data.TimerRemainingTicks == 0, "Resume from Overview");
            UpdateLayout();
            WriteUi(Path.Combine(directory, "home-timer.png"));
            Navigate("work","time");
            stopwatch.Restart();RefreshLabels();
            string initial=timerLabel.Text;
            await Task.Delay(350);
            check(drawingClocks && stopwatchLabel.Text!="00:00.00" && timerLabel.Text!=initial &&
                ClockText(TimeSpan.FromMilliseconds(129),true)=="00:00.12","Render updates both clocks to hundredths");
            stopwatch.Reset();
            data.TimerDueUtc = 0;
            timerInput = null;
            Navigate("work", "edit");
            check(!drawingClocks,"No clock frame handler in editor");
            check(!((UIElement)content.Content).HasAnimatedProperties, "Reduced motion removes page transitions");
            var editor = field(L.T("draft"));
            var oldDraft = editor.Text;
            editor.Text = "Запись экрана и снимки\r\n\r\nВыберите область для записи.\r\nПрежняя область доступна по пробелу.";
            UpdateLayout();
            click(L.T("editor.find") + "   Ctrl+F");
            field(L.T("editor.find")).Text = "ОБЛАСТЬ";
            check(editor.SelectedText == "область" && CountWords("Привет, мир! rock-n-roll 123") == 4,
                "Editor searches without case and counts words");
            int first = editor.SelectionStart;
            click(L.T("editor.next") + "   F3");
            check(editor.SelectionStart > first, "Find next selects the second occurrence");
            UpdateLayout();
            await Task.Delay(80);
            var marker = ((Grid)editor.Parent).Children.OfType<System.Windows.Shapes.Path>().Single();
            WriteUi(Path.Combine(directory, "editor-find.png"));
            check(marker.Data != null && marker.Data.Bounds.Width > 10 && marker.Data.Bounds.Height > 5,
                "The active search result remains highlighted while typing in the search bar" +
                (marker.Data != null ? " " + marker.Data.Bounds : " (focus " + editor.IsKeyboardFocused + ", lines " +
                    editor.LineCount + ", bounds " + MatchBounds(editor) + ")"));
            click(L.T("editor.next") + "   F3");
            check(editor.SelectionStart == first, "Search wraps around");
            editor.Text = oldDraft;

            int before = data.Notes.Count;
            Navigate("capture", null);
            for (int i = 0; i < 8; i++) Result("Text " + i, null);
            click(L.T("capture.older"));
            check(captures.Count == 6 && resultBox.Text == "Text 6" && captures.Last().Text == "Text 2",
                "Capture results are bounded and can be revisited");
            click(L.T("capture.newer"));
            check(resultBox.Text == "Text 7", "Newer result restores the latest text");
            Result("Заказать билеты на поезд\r\nПроверить время отправления", null);
            resultBox.Select(0, 24);
            string selection = resultBox.SelectedText;
            click(L.T("capture.to.note"));
            check(data.Notes.Count == before + 1 && field(L.T("note.text")).Text == selection,
                "A selected excerpt becomes a new note without replacing an existing one");
            field(L.T("note.title")).Text = "Поездка";
            click(L.T("notes.pin"));
            click(L.T("new.note"));
            field(L.T("note.title")).Text = "Планы";
            field(L.T("note.text")).Text = "Проверить расписание";
            var notes = FindUi<ListBox>(content, L.T("notes"));
            check(((Note)notes.Items[0]).Pinned && data.SelectedNote == 0, "Pinned notes sort independently of the stored selection");
            var filter = field(L.T("notes.find"));
            filter.Text = "БИЛЕТЫ";
            check(notes.Items.Count == 1 && field(L.T("note.title")).Text == "Поездка", "Note search matches body text");
            filter.Clear();
            check(notes.SelectedIndex == 0 && data.SelectedNote == 1, "Clearing search retains the selected pinned note");
            SaveWorkspace();
            check(store.Read<Workspace>("workspace.json").Notes[1].Pinned, "Note pins survive saving");
            UpdateLayout();
            WriteUi(Path.Combine(directory,"notes-pinned.png"));
            Navigate("capture", null);
            using (var image = new System.Drawing.Bitmap(Path.Combine(directory, "home-example.png")))
                Result(L.T("screenshot.on.clipboard"), null, Capture.ImageFrom(image), true);
            UpdateLayout();
            check(captureIsArea && copyResult.IsEnabled && !openResult.IsEnabled && resultBox.Visibility == Visibility.Collapsed,
                "Clipboard-only screenshots have a preview and usable image actions");
            WriteUi(Path.Combine(directory, "capture-preview.png"));
            bool opened = false;
            var dismiss = Dispatcher.BeginInvoke(new Action(() =>
            {
                var popup = OwnedWindows.OfType<Window>().FirstOrDefault(w => w.Title == L.T("snapshot"));
                if (popup == null) return;
                opened = popup.IsVisible;
                popup.Close();
            }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            click(L.T("capture.preview"));
            await dismiss.Task;
            check(opened && dialogDepth == 0, "Screenshot preview opens and closes without losing the capture");
            captures.Clear();
            SelectCapture(0);
            check(captureImage == null && !copyResult.IsEnabled && !openResult.IsEnabled, "Clearing session results releases the active image");
        }
    }
}
