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
        private Border noticeBadge;
        private readonly ScaleTransform badgeScale=new ScaleTransform();
        private DockPanel noticeRow;
        private NotchMessage activeNotice;
        private DateTime hideNoticeAt, nextIdle;
        private bool dismissingNotice, idleLeft;
        private int idleMotion,expression;

        private sealed class NotchMessage
        {
            public string Kind, Text, FilePath;
            public string Title { get { return L.Label(Kind); } }
            public bool Layout, Stored, AreaShot;
            public WeakReference<CaptureItem> Result;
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
            noticeTitle = Ui.Text("", 14, "Ink", true);
            noticeText = Ui.Text("", 12, "Muted");
            noticeText.Margin = new Thickness(0, 1, 0, 0);
            noticeText.MaxHeight = 32;
            noticeText.TextTrimming = TextTrimming.CharacterEllipsis;
            var symbol=noticeBadge=new Border { RenderTransform=badgeScale, RenderTransformOrigin=new Point(.5,.5), Margin=new Thickness(0,0,9,0), VerticalAlignment=VerticalAlignment.Center };
            var caption = new DockPanel();
            DockPanel.SetDock(symbol, Dock.Left);
            caption.Children.Add(symbol);
            caption.Children.Add(Ui.Stack(noticeTitle, noticeText));
            var openLog = noticeAction = Ui.Button(L.T("ui.open.event.log"), () =>
            {
                if(activeNotice!=null && activeNotice.Kind=="up.title"){DismissNotice();UpdateDialog();return;}
                if(live!=null && activeNotice==live){if(voice!=null)voice.Stop();return;}
                if(activeNotice!=null && activeNotice.Alarm){DismissNotice();Navigate("work","time",true);return;}
                string destination = activeNotice != null && activeNotice.Layout ? "controls" : "activity";
                bool result = activeNotice != null && new[] { "screenshot", "video", "dictation", "QR", "screen.text" }.Contains(activeNotice.Kind);
                if(!result && activeNotice!=null && activeNotice.FilePath!=null){
                    if(activeNotice.Kind=="media.run"){
                        string file=activeNotice.FilePath;
                        DismissNotice();
                        Safe(L.T("media.transcript"),()=>EditTranscript(file));
                    }else OpenNoticeFile(false);
                    return;
                }
                CaptureItem item;
                if (result && activeNotice.Result != null && activeNotice.Result.TryGetTarget(out item))
                {
                    int index = captures.IndexOf(item);
                    if (index >= 0) SelectCapture(index);
                }
                DismissNotice();
                if (result) Navigate("capture", null, true);
                else Navigate("system", destination, true);
            });
            openLog.Margin = new Thickness(0);
            openLog.Padding = new Thickness(3, 0, 2, 0);
            openLog.BorderThickness = new Thickness(0);
            openLog.Background = Brushes.Transparent;
            openLog.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            openLog.Content = caption;
            var close = Ui.IconButton("\uE711", L.T("ui.dismiss.notification"), ()=>{
                // Hide just the live transcript. The recording still has its
                // tray command, microphone badge and original hotkey.
                if(activeNotice==live)live=null;
                DismissNotice();
            });
            close.Margin = new Thickness(4, 0, 0, 0);
            close.Content=Surface.Glyph("close","Muted",14);
            close.Width = 28;
            close.Background=Surface.Tint("Pearl",23);
            close.MinHeight = 30;
            close.VerticalAlignment = VerticalAlignment.Center;
            var row = noticeRow = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(close, Dock.Right);
            row.Children.Add(close);
            revealFile=Small("\uE8A5",L.T("show.in.file.explorer"),() => OpenNoticeFile(true));
            revealFile.Content = Surface.Glyph("folder","Muted",18);
            revealFile.Visibility=Visibility.Collapsed;
            DockPanel.SetDock(revealFile,Dock.Right);
            row.Children.Add(revealFile);
            noticeMore=Small("\uE712",L.T("files.more"),NoticeActions);
            noticeMore.Width=24;
            noticeMore.Visibility=Visibility.Collapsed;
            DockPanel.SetDock(noticeMore,Dock.Right);
            row.Children.Add(noticeMore);
            MakeShotActions(row);
            row.Children.Add(openLog);
            row.SizeChanged+=(s,e)=>FitNotice();
            noticeHost = new Border
            {
                Width = CatNotch.NoticeWidth - 37, Height = 62, Padding = new Thickness(5,2,9,2),
                CornerRadius = new CornerRadius(21), BorderThickness = new Thickness(1),
                BorderBrush = Brushes.Transparent, Background = Brushes.Black,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 59, 0, 0), RenderTransform = noticeOffset,
                Child = row, Visibility = Visibility.Hidden, IsHitTestVisible = false
            };
        }

        private void FitNotice()
        {
            if(activeNotice==null) return;
            bool shot=shotTools.Visibility==Visibility.Visible;
            bool small=shot && noticeRow.ActualWidth<305;
            noticeBadge.Visibility=small?Visibility.Collapsed:Visibility.Visible;
            noticeTitle.FontSize=small?11.5:14;
            if(shot) {
                foreach(Button tool in shotTools.Children) tool.Width=small?24:30;
                noticeTitle.Text=small?L.T("snapshot"):L.T("screenshot");
            }
            revealFile.Width=small?24:30;
        }

        private void PaintNotice()
        {
            string key=new[]{"keyboard","bt","power","download","shot","time","bell","bell"}
                [Chirp.Group(activeNotice.Kind,activeNotice.Layout)];
            if(activeNotice==live || activeNotice.Kind=="dictation")key="voice";
            if(activeNotice.Kind=="video")key="video";
            if(activeNotice.Kind=="screen.text")key="ocr";
            if(activeNotice.Kind=="QR")key="qr";
            if(activeNotice.Kind=="vpn.notice.connected" || activeNotice.Kind=="vpn.notice.disconnected")key="vpn";
            noticeBadge.Child = new Border { Width = 36, Height = 36, Child = Surface.Glyph(key,"Muted",22) };
            FitNotice();
        }

        private void EnqueueNotice(string title, string text, bool keyboard = false, string filePath=null, bool areaShot=false)
        {
            if (quitting) return;
            var message = new NotchMessage { Kind = L.LegacyKey(title), Text = text, Layout = keyboard, FilePath=filePath, AreaShot=areaShot };
            if ((settings.Quiet || overlayHidden) && !message.Alarm) return;
            if (captures.Count > 0 && (message.Kind == "screenshot" || message.Kind == "video" ||
                message.Kind == "dictation" || message.Kind == "screen.text" || message.Kind == "QR"))
                message.Result = new WeakReference<CaptureItem>(captures[captureIndex]);
            if(message.Kind=="screenshot" && (filePath==null || areaShot))message.Image=captureImage;
            if (keyboard && activeNotice != null && activeNotice.Layout && !dismissingNotice)
            {
                activeNotice.Text = text;
                noticeText.Text = text;
                noticeText.ToolTip = text;
                hideNoticeAt = DateTime.Now.AddSeconds(settings.NoticeSeconds);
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
                if(live!=null && activeNotice==live && pendingNotices.Any(n=>n.Alarm))DismissNotice();
                if (activeNotice!=live && !shotBusy && !dismissingNotice && now >= hideNoticeAt && !noticeHost.IsMouseOver) DismissNotice();
                if (!dismissingNotice || (double)GetValue(NoticeProperty) > .001) return;
                activeNotice = null;
                DrawJob();
                dismissingNotice = false;
                noticeHost.Visibility = Visibility.Hidden;
            }
            if (pendingNotices.Count == 0 && live==null) return;
            if(live!=null && pendingNotices.Any(n=>n.Alarm)){
                while(!pendingNotices.Peek().Alarm)pendingNotices.Enqueue(pendingNotices.Dequeue());
                activeNotice=pendingNotices.Dequeue();
            }else activeNotice = live??pendingNotices.Dequeue();
            DrawJob();
            if(activeNotice!=live && settings.CatSound && !activeNotice.Alarm && !testMode)
                Chirp.Play(Chirp.Tone(settings,Chirp.Group(activeNotice.Kind,activeNotice.Layout)));
            revealFile.Visibility=activeNotice.FilePath==null ? Visibility.Collapsed : Visibility.Visible;
            bool shot=activeNotice.Kind=="screenshot" && (activeNotice.FilePath!=null || activeNotice.Image!=null);
            shotTools.Visibility=shot?Visibility.Visible:Visibility.Collapsed;
            noticeMore.Visibility=shot || activeNotice.FilePath!=null ? Visibility.Visible : Visibility.Collapsed;
            shotShelf.IsEnabled=!activeNotice.Stored;
            shotPin.Visibility = activeNotice.AreaShot && activeNotice.Image != null ? Visibility.Visible : Visibility.Collapsed;
            string actionLabel = L.T(activeNotice.Alarm ? "time" : activeNotice.Kind=="media.run"?"media.transcript":activeNotice.Kind=="download.complete"?"download.open":activeNotice.FilePath!=null && activeNotice.Result==null ? "open.file" :
                activeNotice.Result != null ? "capture.results" : "ui.open.event.log");
            if(activeNotice==live || activeNotice.Kind=="up.title")actionLabel=activeNotice.Title;
            noticeAction.ToolTip = actionLabel;
            AutomationProperties.SetName(noticeAction, actionLabel);
            noticeTitle.Text = activeNotice.Title;
            noticeTitle.TextWrapping=TextWrapping.NoWrap;noticeTitle.TextTrimming=TextTrimming.CharacterEllipsis;
            noticeText.Text = shot?(activeNotice.FilePath==null?L.T("ui.on.clipboard"):"PNG"):activeNotice.Text;
            noticeText.ToolTip = activeNotice.Text;
            PaintNotice();
            noticeHost.Visibility = Visibility.Visible;
            hideNoticeAt = now.AddSeconds(settings.NoticeSeconds);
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
            if(!expanded && fileJobs.Any(x=>!x.Finished)){ShowJobs();return;}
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
                if ((now - hoverAt).TotalMilliseconds >= settings.HoverDelay)
                {
                    Expand(false);
                    return;
                }
            }
            else hoverAt = DateTime.MinValue;

            if(!expanded)return;
            // The pointer can still be on the activation strip while the panel grows from zero.
            bool inside = (settings.HideRest && overCrown) || cat.Contains(position);
            if (inside) manualOpenUntil = DateTime.MinValue;
            if (expanded && tour==-2 && settings.AutoHide && now >= manualOpenUntil && pin.IsChecked != true && !editing && !inside)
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
            cat.SetSurface(open, notice, settings.NoticeCat);
            double noticeTop = settings.NoticeCat ? CatNotch.FaceBand : CatNotch.CompactNoticeTop;
            noticeHost.Margin = new Thickness(0, noticeTop, 0, 0);
            double contents = Math.Max(0, Math.Min(1, (open - .32) / .61));
            body.Opacity = contents * contents * (3 - 2 * contents);
            bodyOffset.Y = -13 * (1 - contents) * (1 - contents);
            // The message temporarily occupies the wordmark slot. Keep controls under the cursor still.
            double logicalWidth=Width/Math.Max(.65,Math.Min(1.45,settings.Zoom/100.0));
            notch.Width=open>.65?74:crownHitWidth;
            double available = Math.Max(160, logicalWidth - actionWidth - 52);
            double closedWidth = CatNotch.NoticeWidth - 37;
            double targetWidth = Math.Min(available, 410);
            if(activeNotice!=null || notice>0){
                noticeHost.Width = closedWidth + (targetWidth - closedWidth) * open;
                noticeHost.Height = 62 - 12 * open;
                noticeOffset.X = (22 + (targetWidth - logicalWidth) / 2) * open;
                noticeText.MaxHeight = open > .5 ? 16 : 32;
            }
            if (logoRow != null) logoRow.Opacity = 1 - Math.Min(1, notice * 2);
            body.Visibility = expanded || open > .001 ? Visibility.Visible : Visibility.Hidden;
            body.IsHitTestVisible = expanded && open >= .94;
            noticeHost.Opacity = Math.Max(0, Math.Min(1, (notice - .38) / .52));
            // Follow the shell's animation clock, including reversals and reduced motion.
            if(activeNotice!=null) {
                double remaining=1-noticeHost.Opacity;
                badgeScale.ScaleX=badgeScale.ScaleY=1-.23*remaining*remaining;
            }
            noticeOffset.Y = -10 * (1 - notice) - (noticeTop - CatNotch.CompactNoticeTop) * open;
            noticeHost.IsHitTestVisible = activeNotice != null && !dismissingNotice && notice >= .93;
        }

        private TimeSpan TransitionTime()
        {
            return TimeSpan.FromMilliseconds(Math.Max(100, Math.Min(270, settings.MotionMs * .68)));
        }

        private void AnimateArrival(UIElement element, double x, double y)
        {
            if (!settings.Animate) return;
            var duration = TransitionTime();
            var offset = new TranslateTransform();
            element.RenderTransform = offset;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            if (x != 0) offset.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, 0, duration)
                { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
            if (y != 0) offset.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y, 0, duration)
                { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
            element.BeginAnimation(OpacityProperty, new DoubleAnimation(.35, 1, duration)
                { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        }

        private int revealSequence;
        private void AnimateShell(DependencyProperty property, double target, bool animate)
        {
            double start = (double)GetValue(property);
            int sequence=property==RevealProperty?++revealSequence:0;
            if (!animate || Math.Abs(target - start) < .001)
            {
                if(sequence!=0)body.CacheMode=null;
                SetCurrentValue(property, target);
                BeginAnimation(property, null);
                ApplyShell();
                return;
            }
            double duration = (property == NoticeProperty ? Math.Max(155, Math.Min(410, settings.MotionMs * 1.12)) :
                Math.Max(120,Math.Min(1200,settings.MotionMs))) * (.38 + .62 * Math.Abs(target - start));
            if (target == 0) duration *= .82;
            var transition = new DoubleAnimation(start, target, TimeSpan.FromMilliseconds(duration))
            {
                FillBehavior = FillBehavior.HoldEnd,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            if(sequence!=0 && !settings.SoftwarePanel && (RenderCapability.Tier>>16)>0){
                // Composite a single layer for the moving/fading page, then
                // restore native text rendering as soon as the motion finishes.
                if(body.CacheMode==null)body.CacheMode=new BitmapCache{
                    RenderAtScale=Math.Max(1,settings.Zoom/100.0)
                };
                transition.Completed+=(s,e)=>{if(revealSequence==sequence)body.CacheMode=null;};
            }else if(sequence!=0)body.CacheMode=null;
            BeginAnimation(property, transition, HandoffBehavior.SnapshotAndReplace);
        }

        private void UpdatePin()
        {
            bool keepOpen = pin.IsChecked == true;
            string label = keepOpen ? L.T("ui.unpin.panel") : L.T("ui.pin.panel");
            pin.ToolTip = label;
            AutomationProperties.SetName(pin, label);
            pin.Content = Surface.Glyph(keepOpen?"pinned":"pin", keepOpen ? "AccentInk" : "Muted", 18);
            leaveAt = manualOpenUntil = DateTime.MinValue;
        }
    }
}
