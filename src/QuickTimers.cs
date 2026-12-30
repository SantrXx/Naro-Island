using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private Button homeTimerAction;
        private DockPanel upcomingRow;
        private TextBlock homeUpcomingLabel;

        private void AttachTimerMenu(Button target)
        {
            var menu = new ContextMenu { PlacementTarget = target };
            target.ContextMenu = menu;
            menu.Opened += (s,e) => dialogDepth++;
            menu.Closed += (s,e) => dialogDepth--;
            target.ContextMenuOpening += (s,e) =>
            {
                menu.Items.Clear();
                if (data.TimerDueUtc > 0 || data.TimerRemainingTicks > 0)
                {
                    var toggle = new MenuItem { Header = Ui.Text(L.T(data.TimerDueUtc > 0 ? "pause" : "resume")) };
                    toggle.Click += (sender,args) => ToggleActiveTimer();
                    var extend = new MenuItem { Header = Ui.Text(L.T("timer.extend")) };
                    extend.Click += (sender,args) => { if (data.TimerDueUtc > 0 || data.TimerRemainingTicks > 0) ExtendTimer(); };
                    menu.Items.Add(toggle);
                    menu.Items.Add(extend);
                }
                else
                {
                    foreach (int minutes in new[] {5, 10, 15, 25, 45, 60})
                    {
                        var item = new MenuItem { Header = Ui.Text(L.T("timer.preset", minutes)) };
                        item.Click += (sender,args) => StartPreset(minutes);
                        menu.Items.Add(item);
                    }
                }
            };
        }

        private void StartPreset(int minutes)
        {
            if (data.TimerDueUtc > 0 || data.TimerRemainingTicks > 0) return;
            timerInput = minutes.ToString("00") + ":00";
            ToggleTimer(timerInput);
        }

        private void ToggleActiveTimer()
        {
            if (data.TimerDueUtc > 0 || data.TimerRemainingTicks > 0) ToggleTimer("");
        }

        private void RefreshUpcoming()
        {
            bool paused = data.TimerRemainingTicks > 0;
            var next = data.Reminders.OrderBy(item => item.DueUtc).FirstOrDefault();
            bool showTimer = data.TimerDueUtc > 0 && (next == null || data.TimerDueUtc < next.DueUtc) ||
                paused && next == null;
            upcomingRow.Visibility=showTimer || next!=null?Visibility.Visible:Visibility.Collapsed;
            homeUpcomingLabel.Text = L.T(showTimer ? "timer" : "up.next");
            homeTimerAction.Visibility = showTimer ? Visibility.Visible : Visibility.Collapsed;
            if (showTimer)
            {
                long ticks = paused ? data.TimerRemainingTicks : Math.Max(0, data.TimerDueUtc - DateTime.UtcNow.Ticks);
                reminderPreview.Text = ClockText(TimeSpan.FromTicks(ticks), true);
                reminderPreview.Foreground = Ui.Brush(paused ? "Muted" : "AccentInk");
                string label = L.T(paused ? "resume" : "pause");
                homeTimerAction.Content = label;
                AutomationProperties.SetName(homeTimerAction, label);
                reminderPreview.ToolTip = null;
                return;
            }
            reminderPreview.Foreground = Ui.Brush("Muted");
            if (next == null) reminderPreview.Text = L.T("no.upcoming.reminders");
            else
            {
                DateTime dueLocal = new DateTime(next.DueUtc, DateTimeKind.Utc).ToLocalTime();
                string format = dueLocal.Date == DateTime.Today ? "HH:mm" : (L.English ? "MMM d, HH:mm" : "d MMM, HH:mm");
                reminderPreview.Text = dueLocal.ToString(format,L.Culture) + "   ·   " + next.Text;
            }
            reminderPreview.ToolTip = next == null ? null : next.ToString();
        }
    }
}
