using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private static readonly DependencyProperty RevealProperty = ShellProgress("Reveal");
        private static readonly DependencyProperty NoticeProperty = ShellProgress("Notice");
        private readonly Queue<NotchMessage> pendingNotices = new Queue<NotchMessage>();
        private readonly TranslateTransform noticeOffset = new TranslateTransform();
        private readonly TranslateTransform bodyOffset = new TranslateTransform();
        private readonly Random idleRandom = new Random();
        private Button revealFile, noticeAction;
        private Border noticeHost;
        private TextBlock noticeTitle, noticeText;
        private NotchMessage activeNotice;
        private DateTime hideNoticeAt, nextIdle;
        private bool dismissingNotice, idleLeft;
        private int idleMotion,expression;

        private sealed class NotchMessage
        {
            public string Kind, Text, FilePath;
            public string Title { get { return L.Label(Kind); } }
            public bool Layout, Stored, AreaShot;
            public System.Windows.Media.Imaging.BitmapSource Image;
            public bool Alarm { get { return NoticeIsAlarm(Kind); } }
        }

        private static bool NoticeIsAlarm(string kind) { return kind == "timer" || kind == "reminder"; }

        private static DependencyProperty ShellProgress(string name)
        {
            return DependencyProperty.Register(name, typeof(double), typeof(NaroWindow),
                new PropertyMetadata(0.0, (s, e) => ((NaroWindow)s).ApplyShell()));
        }

        private void CreateNotice()
        {
            noticeTitle = Ui.Text("", 13, "Ink", true);
            noticeText = Ui.Text("", 12, "Muted");
            noticeText.Margin = new Thickness(0, 1, 0, 0);
            noticeText.MaxHeight = 32;
            noticeText.TextTrimming = TextTrimming.CharacterEllipsis;
            var symbol = Ui.Icon("\uEA8F", "Accent", 15);
            symbol.Margin = new Thickness(0, 0, 10, 0);
            var caption = new DockPanel();
            DockPanel.SetDock(symbol, Dock.Left);
            caption.Children.Add(symbol);
            caption.Children.Add(Ui.Stack(noticeTitle, noticeText));
            var openLog = noticeAction = Ui.Button(L.T("ui.open.event.log"), () =>
            {
                if(activeNotice!=null && activeNotice.Kind=="download.complete" && activeNotice.FilePath!=null){ OpenNoticeFile(false); return; }
                string destination = activeNotice != null && activeNotice.Layout ? "controls" : "activity";
                bool result = activeNotice != null && new[] { "screenshot", "video", "dictation", "QR", "screen.text" }.Contains(activeNotice.Kind);
                DismissNotice();
                if (result) Navigate("capture", null, true);
                else Navigate("system", destination, true);
            });
            openLog.Margin = new Thickness(0);
            openLog.Padding = new Thickness(8, 0, 4, 0);
            openLog.BorderThickness = new Thickness(0);
            openLog.Background = Brushes.Transparent;
            openLog.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            openLog.Content = caption;
            var close = Ui.IconButton("\uE711", L.T("ui.dismiss.notification"), DismissNotice);
            close.Margin = new Thickness(4, 0, 0, 0);
            close.Width = 29;
            close.MinHeight = 30;
            close.VerticalAlignment = VerticalAlignment.Center;
            var row = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(close, Dock.Right);
            row.Children.Add(close);
            revealFile=Small("\uE8A5",L.T("show.in.file.explorer"),() => OpenNoticeFile(true));
            revealFile.Content = OutlineIcon("M1 16V3Q1 2 2 2H8L10 5H18Q19 5 19 6V16Q19 17 18 17H2Q1 17 1 16Z M1 8H19");
            revealFile.Visibility=Visibility.Collapsed;
            DockPanel.SetDock(revealFile,Dock.Right);
            row.Children.Add(revealFile);
            MakeShotActions(row);
            row.Children.Add(openLog);
            row.SizeChanged+=(s,e)=>{
                bool small=shotTools.Visibility==Visibility.Visible && row.ActualWidth<305;
                symbol.Visibility=small?Visibility.Collapsed:Visibility.Visible;
                noticeTitle.FontSize=small?11:13;
                if(shotTools.Visibility==Visibility.Visible){
                    foreach(Button tool in shotTools.Children)tool.Width=small?26:32;
                    revealFile.Width=small?26:32;
                    noticeTitle.Text=small?L.T("snapshot"):L.T("screenshot");
                }else revealFile.Width=32;
            };
            noticeHost = new Border
            {
                Width = CatNotch.NoticeWidth - 37, Height = 62, Padding = new Thickness(4),
                CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(0),
                BorderBrush = Ui.Brush("Edge"), Background = Ui.Brush("Card"),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 59, 0, 0), RenderTransform = noticeOffset,
                Child = row, Visibility = Visibility.Hidden, IsHitTestVisible = false
            };
        }

        private void EnqueueNotice(string title, string text, bool keyboard = false, string filePath=null, bool areaShot=false)
        {
            if (quitting) return;
            var message = new NotchMessage { Kind = L.LegacyKey(title), Text = text, Layout = keyboard, FilePath=filePath, AreaShot=areaShot };
            if ((settings.Quiet || overlayHidden) && !message.Alarm) return;
            if(message.Kind=="screenshot" && (filePath==null || areaShot))message.Image=captureImage;
            if (keyboard && activeNotice != null && activeNotice.Layout && !dismissingNotice)
            {
                activeNotice.Text = text;
                noticeText.Text = text;
                noticeText.ToolTip = text;
                hideNoticeAt = DateTime.Now.AddSeconds(1.7);
                return;
            }
            if (keyboard)
            {
                foreach (NotchMessage entry in pendingNotices)
                {
                    if (!entry.Layout) continue;
                    entry.Text = text;
                    return;
                }
            }
            if (pendingNotices.Count >= 12)
            {
                var drop = pendingNotices.FirstOrDefault(entry => !entry.Alarm);
                if (drop == null && !message.Alarm) return;
                if (drop != null)
                {
                    int count = pendingNotices.Count;
                    while (count-- > 0)
                    {
                        var entry = pendingNotices.Dequeue();
                        if (entry != drop) pendingNotices.Enqueue(entry);
                    }
                }
            }
            pendingNotices.Enqueue(message);
        }

        private void SilenceNotices()
        {
            if (activeNotice != null && !activeNotice.Alarm) DismissNotice();
            int count = pendingNotices.Count;
            for (int i = 0; i < count; i++)
            {
                var next = pendingNotices.Dequeue();
                if (next.Alarm) pendingNotices.Enqueue(next);
            }
        }

        private void AdvanceNotices(DateTime now)
        {
            if (activeNotice != null)
            {
                if (!shotBusy && !dismissingNotice && now >= hideNoticeAt && !noticeHost.IsMouseOver) DismissNotice();
                if (!dismissingNotice || (double)GetValue(NoticeProperty) > .001) return;
                activeNotice = null;
                dismissingNotice = false;
                noticeHost.Visibility = Visibility.Hidden;
            }
            if (pendingNotices.Count == 0) return;
            activeNotice = pendingNotices.Dequeue();
            if(settings.CatSound && !activeNotice.Alarm && !testMode)
                Chirp.Play(Chirp.Tone(settings,Chirp.Group(activeNotice.Kind,activeNotice.Layout)));
            revealFile.Visibility=activeNotice.FilePath==null ? Visibility.Collapsed : Visibility.Visible;
            bool shot=activeNotice.Kind=="screenshot" && (activeNotice.FilePath!=null || activeNotice.Image!=null);
            shotTools.Visibility=shot?Visibility.Visible:Visibility.Collapsed;
            shotShelf.IsEnabled=!activeNotice.Stored;
            shotPin.Visibility = activeNotice.AreaShot && activeNotice.Image != null ? Visibility.Visible : Visibility.Collapsed;
            string actionLabel = L.T(activeNotice.Kind == "download.complete" ? "download.open" : "ui.open.event.log");
            noticeAction.ToolTip = actionLabel;
            AutomationProperties.SetName(noticeAction, actionLabel);
            noticeTitle.Text = activeNotice.Title;
            noticeTitle.TextWrapping=TextWrapping.NoWrap;noticeTitle.TextTrimming=TextTrimming.CharacterEllipsis;
            noticeText.Text = shot?(activeNotice.FilePath==null?L.T("ui.on.clipboard"):"PNG"):activeNotice.Text;
            noticeText.ToolTip = activeNotice.Text;
            noticeHost.Visibility = Visibility.Visible;
            hideNoticeAt = now.AddSeconds(activeNotice.Layout ? 1.7 : settings.NoticeSeconds);
            AnimateShell(NoticeProperty, 1, settings.Animate);
        }

        private void DismissNotice()
        {
            if (activeNotice == null || dismissingNotice) return;
            dismissingNotice = true;
            AnimateShell(NoticeProperty, 0, settings.Animate);
        }

        private void ToggleFromNotch()
        {
            if (!expanded || (double)GetValue(RevealProperty) < .96) Expand(false);
            else Collapse();
        }

        private void ProcessPointer(Point position, DateTime now, bool editing)
        {
            bool overCrown = cat.OverCrown(position);
            if (!overCrown) waitForExit = false;
            if (!expanded && !waitForExit && (settings.Hover || settings.HideRest) && overCrown && now >= suppressHover)
            {
                if (hoverAt == DateTime.MinValue) hoverAt = now;
                if ((now - hoverAt).TotalMilliseconds >= settings.HoverDelay) Expand(false);
            }
            else hoverAt = DateTime.MinValue;

            if(!expanded)return;
            bool inside = cat.Contains(position);
            if (inside) manualOpenUntil = DateTime.MinValue;
            if (expanded && settings.AutoHide && now >= manualOpenUntil && pin.IsChecked != true && !editing && !inside)
            {
                if (leaveAt == DateTime.MinValue) leaveAt = now;
                if ((now - leaveAt).TotalMilliseconds >= settings.CloseDelay) Collapse();
            }
            else leaveAt = DateTime.MinValue;
        }

        private bool EditingField()
        {
            if (!IsActive) return false;
            var focused = Keyboard.FocusedElement as DependencyObject;
            while (focused != null && focused != this)
            {
                if (focused is TextBoxBase || focused is PasswordBox || focused is ComboBox) return true;
                focused = LogicalTreeHelper.GetParent(focused) ??
                    (focused is Visual ? VisualTreeHelper.GetParent(focused) : null);
            }
            return false;
        }

        private void AnimateCat(Point pointer, DateTime now)
        {
            if (!settings.Animate) return;
            if (expanded)
            {
                if (settings.FollowPointer) cat.LookAt(pointer);
                if (now >= nextBlink)
                {
                    if(settings.IdleMotion)cat.Gesture(expression++);else cat.Blink();
                    nextBlink=now.AddSeconds(3.1+idleRandom.NextDouble()*2.2);
                }
                return;
            }
            if (settings.HideRest || !settings.IdleMotion || activeNotice != null || now < nextIdle) return;
            switch (idleMotion++ % 4)
            {
                case 0: cat.Breathe(); break;
                case 1: idleLeft = !idleLeft; cat.Twitch(idleLeft); break;
                case 2: cat.Breathe(); break;
                default: cat.Twitch(!idleLeft); cat.Breathe(); break;
            }
            nextIdle = now.AddSeconds(3.8 + idleRandom.NextDouble() * 3);
        }

        private void ApplyShell()
        {
            if (body == null || noticeHost == null) return;
            double open = (double)GetValue(RevealProperty);
            double notice = (double)GetValue(NoticeProperty);
            cat.SetSurface(open, notice);
            double contents = Math.Max(0, Math.Min(1, (open - .39) / .44));
            body.Opacity = contents;
            bodyOffset.Y = -17 * (1 - open);
            // The message temporarily occupies the wordmark slot. Keep controls under the cursor still.
            double logicalWidth=Width/Math.Max(.65,Math.Min(1.45,settings.Zoom/100.0));
            notch.Width=open>.65?74:crownHitWidth;
            double available = Math.Max(160, logicalWidth - actionWidth - 52);
            double closedWidth = CatNotch.NoticeWidth - 37;
            double targetWidth = Math.Min(available, 410);
            noticeHost.Width = closedWidth + (targetWidth - closedWidth) * open;
            noticeHost.Height = 62 - 12 * open;
            noticeOffset.X = (22 + (targetWidth - logicalWidth) / 2) * open;
            noticeText.MaxHeight = open > .5 ? 16 : 32;
            if (logoRow != null) logoRow.Opacity = 1 - Math.Min(1, notice * 2);
            body.Visibility = expanded || open > .001 ? Visibility.Visible : Visibility.Hidden;
            body.IsHitTestVisible = expanded && open >= .94;
            noticeHost.Opacity = Math.Max(0, Math.Min(1, (notice - .38) / .52));
            noticeOffset.Y = -10 * (1 - notice) - 54 * open;
            noticeHost.IsHitTestVisible = activeNotice != null && !dismissingNotice && notice >= .93;
        }

        private void AnimateShell(DependencyProperty property, double target, bool animate)
        {
            double start = (double)GetValue(property);
            if (!animate || Math.Abs(target - start) < .001)
            {
                SetCurrentValue(property, target);
                BeginAnimation(property, null);
                ApplyShell();
                return;
            }
            double duration = (property == NoticeProperty ? 410 : Math.Max(120,Math.Min(1200,settings.MotionMs))) * (.55 + .45 * Math.Abs(target - start));
            var transition = new DoubleAnimation(start, target, TimeSpan.FromMilliseconds(duration))
            {
                FillBehavior = FillBehavior.HoldEnd,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            BeginAnimation(property, transition, HandoffBehavior.SnapshotAndReplace);
        }

        private void UpdatePin()
        {
            bool keepOpen = pin.IsChecked == true;
            string label = keepOpen ? L.T("ui.unpin.panel") : L.T("ui.pin.panel");
            pin.ToolTip = label;
            AutomationProperties.SetName(pin, label);
            pin.Content = Ui.Icon(keepOpen ? "\uE77A" : "\uE718", keepOpen ? "Accent" : "Muted", 15);
            leaveAt = manualOpenUntil = DateTime.MinValue;
        }
    }
}
