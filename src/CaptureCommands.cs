using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private Task CaptureCommand(string id)
        {
            switch (id)
            {
                case "shot": return RunCapture("shot", false);
                case "shotFull": return RunCapture("shot", true);
                case "video": return RunCapture("video", true);
                case "videoArea": return RunCapture("video", false);
                default: throw new ArgumentException("Unknown capture command", "id");
            }
        }

        private string CaptureLabel(string id)
        {
            if (id == "shot") return L.T("area.screenshot.2");
            if (id == "shotFull") return L.T("capture.full.shot");
            if (video != null) return L.T("stop.recording");
            return id == "video" ? L.T("record.full.screen") : L.T("record.area");
        }

        private string KeyLabel(string id)
        {
            string key;
            return settings.Hotkeys.TryGetValue(id, out key) ? key ?? "" : "";
        }

        private bool stoppingFromTray;
        private void AddCaptureTrayItems(Forms.ContextMenuStrip menu)
        {
            foreach (string id in new[] { "shot", "shotFull", "video", "videoArea" })
            {
                var item = new Forms.ToolStripMenuItem(CaptureLabel(id));
                item.Tag=id;
                item.Click += async (s, e) => {
                    if(video!=null && (id=="video" || id=="videoArea")){
                        stoppingFromTray=true;
                        if(pin.IsChecked!=true)Collapse(false);
                        waitForExit=true;
                        suppressHover=DateTime.Now.AddSeconds(1);
                    }
                    await CaptureCommand(id);
                };
                menu.Opening += (s, e) =>
                {
                    item.Text = CaptureLabel(id);
                    item.Available = video == null || id != "videoArea";
                    item.ShortcutKeyDisplayString = video != null && id == "video" && KeyLabel(id) == ""
                        ? KeyLabel("videoArea") : KeyLabel(id);
                };
                menu.Items.Add(item);
            }
        }

        private void AttachCaptureMenu(Button target, string command)
        {
            var menu = new ContextMenu { PlacementTarget = target };
            target.ContextMenu = menu;
            menu.Opened += (s, e) => dialogDepth++;
            menu.Closed += (s, e) => dialogDepth--;
            target.ContextMenuOpening += (s, e) =>
            {
                menu.Items.Clear();
                string[] commands = command == "shot" ? new[] { "shot", "shotFull" } :
                    video == null ? new[] { "video", "videoArea" } : new[] { "video" };
                foreach (string id in commands)
                {
                    var item = new MenuItem { Header = Ui.Row(Ui.Text(CaptureLabel(id), 13),
                        Ui.Text("    " + KeyLabel(id), 12, "KeyInk")) };
                    AutomationProperties.SetName(item, CaptureLabel(id));
                    item.Click += (sender, args) =>
                    {
                        menu.IsOpen = false;
                        Dispatcher.BeginInvoke(new Action(async () => await CaptureCommand(id)));
                    };
                    menu.Items.Add(item);
                }
            };
        }

        private TextBlock recordCaption;
        private Button CaptureKey(string id, string name, bool primary)
        {
            string color = primary ? "AccentInk" : "Ink";
            var button = Ui.Button(name, async () => await CaptureCommand(id), primary);
            button.Margin = new Thickness(0, 0, 0, primary ? 6 : 1);
            button.Padding = new Thickness(12, 4, 12, 4);
            button.Height = 36;
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            string label = id == "video" ? L.T("full.screen") : id == "shotFull" ? name : L.T("capture.region");
            var title = Single(label, 13, color);
            title.FontWeight = FontWeights.SemiBold;
            title.VerticalAlignment = VerticalAlignment.Center;
            if (id == "video") recordCaption = title;
            var key = Single(KeyLabel(id), 11, primary ? "AccentInk" : "Muted");
            key.Opacity = .9;
            key.VerticalAlignment = VerticalAlignment.Center;
            key.Margin = new Thickness(6,0,0,0);
            DockPanel.SetDock(key, Dock.Right);
            if (settings.Width < 510)
            {
                button.Height = 43;
                button.Padding = new Thickness(10, 2, 10, 2);
                key.Margin = new Thickness(0);
                if (key.Text.Length == 0) key.Visibility = Visibility.Collapsed;
                button.Content = Ui.Stack(title, key);
            }
            else button.Content = new DockPanel { Children = {key, title} };
            button.ToolTip = name + "   " + KeyLabel(id);
            return button;
        }

        private Border CaptureGroup(string glyph, string title, string info, Button first, Button second)
        {
            var detail = Single(info, 11, "Muted");
            detail.Margin = new Thickness(0, 0, 3, 10);
            detail.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(detail, Dock.Right);
            var heading = new DockPanel { Children = {detail, Ui.Caption(glyph, title)} };
            return Ui.Card(Ui.Stack(heading, first, second), 11);
        }

        private void PaintRecording()
        {
            if (videoButton == null) return;
            bool recording = video != null;
            videoArea.IsEnabled = !recording;
            string label = recording ? L.T("stop.recording") : L.T("record.full.screen");
            recordCaption.Text = recording ? L.T("stop") : L.T("full.screen");
            if (AutomationProperties.GetName(videoButton) == label) return;
            AutomationProperties.SetName(videoButton, label);
            videoButton.ToolTip = label + "   " + KeyLabel("video");
        }
    }
}
