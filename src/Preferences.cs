using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private void OpenSettings()
        {
            if (dialogDepth > 0 || quitting || capturing) return;
            Expand(true);
            dialogDepth++;
            try
            {
                settings.StartWithWindows = !string.IsNullOrEmpty(Platform.ReadStartup());
                var dialog = new PreferencesWindow(this, settings, profiles);
                dialog.TryApply = ApplySettings;
                RegisterKeys(new Dictionary<string,string>());
                try{dialog.ShowDialog();}
                finally{RegisterKeys(settings.Hotkeys);}
            }
            catch (Exception e) { Tell(L.T("settings"), e.Message, true); }
            finally { dialogDepth--; }
        }

        private void ApplySettings(Settings next)
        {
            Settings previous = settings;
            string originalStartup = Platform.ReadStartup();
            string desiredStartup = next.StartWithWindows ? Platform.StartupCommand(Assembly.GetExecutingAssembly().Location) : null;
            IList<string> failed = RegisterKeys(next.Hotkeys);
            if (failed.Count > 0)
            {
                RegisterKeys(new Dictionary<string,string>());
                throw new InvalidOperationException(L.T("shortcuts.taken.or.unavailable") + string.Join(", ", failed));
            }
            try
            {
                if (originalStartup != desiredStartup)
                    Platform.WriteStartup(desiredStartup);
                store.Write("settings.json", next);
            }
            catch
            {
                RegisterKeys(new Dictionary<string,string>());
                if (originalStartup != desiredStartup)
                {
                    try { Platform.WriteStartup(originalStartup); }
                    catch (Exception e) { SetStatus(L.T("could.not.restore.the.startup.setting") + e.Message); }
                }
                throw;
            }
            settings = next;
            if(previous.SoftwarePanel!=next.SoftwarePanel)SetPanelRenderer();
            if(previous.LanMode!=next.LanMode || previous.ProtectedLanPin!=next.ProtectedLanPin)ConfigureLan();
            if (next.InterfaceLanguage != L.Language)
                MessageBox.Show(this, L.T("language.restart.message"), L.T("naro.settings"), MessageBoxButton.OK, MessageBoxImage.Information);
            SyncHud();
            if(previous.GeoVpn!=next.GeoVpn || previous.VpnClient!=next.VpnClient || previous.Vpn!=next.Vpn)
            {
                if (previous.VpnClient != next.VpnClient || previous.Vpn != next.Vpn) observedVpnClient = null;
                SetVpnState(false,null,L.T("checking"));
            }
            lastSystemCheck = DateTime.MinValue;
            if(previous.NotifyDownloads!=next.NotifyDownloads) WatchDownloads();
            if (next.Quiet) SilenceNotices();
            if (previous.TimerMinutes != next.TimerMinutes) timerInput = null;
            if (!next.IdleMotion || !next.FollowPointer) cat.StopMotion();
            SetAccent();
            UpdatePin();
            if (!next.Animate)
            {
                cat.StopMotion();
                AnimateShell(RevealProperty, 1, false);
                AnimateShell(NoticeProperty, activeNotice != null && !dismissingNotice ? 1 : 0, false);
            }
            if (previous.City != next.City || previous.ShowWeather!=next.ShowWeather)
            {
                weather = null;
                weatherError = null;
                lastWeather = DateTime.MinValue;
            }
            if (previous.PingHost != next.PingHost) pingResult = null;
            if (!settings.Clipboard) clipDelay.Stop();
            else if (!previous.Clipboard) clipSeen=Platform.GetClipboardSequenceNumber();
            if (next.Clipboard && previous.HistoryLimit != next.HistoryLimit)
                Safe(L.T("clipboard"), () => clipboard.Save(next.HistoryLimit));
            headerActions.Children[2].SetValue(ToolTipProperty,L.T("search.2")+Shortcut("search",""));
            Reposition(); Render();
            SetStatus(L.T("settings.saved"));
        }
    }

    internal sealed partial class PreferencesWindow : Window
    {
        private readonly Settings current;
        private readonly Dictionary<string, TextBox> keys = new Dictionary<string, TextBox>();
        private readonly StackPanel categories = new StackPanel();
        private readonly Dictionary<string, StackPanel> groups = new Dictionary<string, StackPanel>();
        private readonly TextBox shotFolder,videoFolder,recorderFolder,dictationFolder;
        private readonly TextBox ollama;
        private readonly CheckBox autoUpdate;
        private readonly CheckBox softwarePanel;
        private readonly CheckBox recordPanel,skipQuestions,askTranscript,spectrumSwitch,allowTranslation;
        private readonly ComboBox transcriptFormat,translationDirection,translationService;
        private readonly ComboBox interfaceLanguage = new ComboBox();
        private readonly ComboBox[] tones=new ComboBox[Chirp.Groups.Length];
        private readonly CheckBox noticeCat, notifyVpn, followArtwork, hideRest, geoVpn, catSound, downloadAlerts, hideFullscreen, hideRecording, autoHide, idleMotion, followPointer, quiet, showWeather, trackImages, trackFiles;
        private readonly CheckBox closeAfterCopy, saveShots, copyShots, recordCursor, wrapText;
        private readonly ComboBox vpnClient = new ComboBox();
        private readonly ComboBox format=new ComboBox{MinHeight=30}, quality=new ComboBox{MinHeight=30};
        private readonly ComboBox widget = new ComboBox();
        private readonly ComboBox crownShape = new ComboBox();
        private readonly TextBox crownSize, zoom, motionMs, hoverDelay, closeDelay, noticeSeconds, shotDelay, timerMinutes, reminderMinutes, editorSize;
        private readonly ScrollViewer scroll;
        private readonly TextBlock issue;
        private readonly TextBox accent, width, city, ping, vpn, output, fps, size, language, voiceLanguage, model, api, limit;
        private readonly PasswordBox secret;
        private bool keyEdited;
        private readonly ComboBox display, capture;
        private readonly CheckBox hover, animations, startup, clipboard, layout, devices, power, sound, telemetry, afterDrag;
        public Action<Settings> TryApply;

        public PreferencesWindow(Window owner, Settings settings, Platform.VpnProfile[] profiles)
        {
            current = settings;
            Owner = owner;
            Title = L.T("naro.settings");
            WindowStyle = WindowStyle.None;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            AllowsTransparency=true;
            MinWidth = 390;
            Width = Math.Min(735, SystemParameters.WorkArea.Width - 24);
            Height = Math.Min(620, SystemParameters.WorkArea.Height - 30);
            Background = Brushes.Transparent;
            Foreground = Ui.Brush("Ink");
            var title = Ui.Text(L.T("naro.settings") + "  ·  " + Program.Version, 19, "Ink", true);
            title.VerticalAlignment=VerticalAlignment.Center;
            var close = Ui.IconButton("\uE8BB", L.T("close"), Close);
            close.Margin = new Thickness(0);
            close.Background = Brushes.Transparent;
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
            header.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ButtonState == MouseButtonState.Pressed) DragMove();
            };
            DockPanel.SetDock(close, Dock.Right);
            header.Children.Add(close); header.Children.Add(title);

            var root = new DockPanel();
            DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
            issue = Ui.Text("", 12, "Red", true);
            var save = Ui.Primary(L.T("save.settings"), Save);
            var cancel = Ui.Button(L.T("cancel"), Close);
            save.Margin = new Thickness(9,0,0,0);
            save.Padding = new Thickness(17,7,17,7);
            cancel.Margin = new Thickness(0);
            cancel.Padding = new Thickness(16,7,16,7);
            cancel.MinHeight = save.MinHeight;
            var buttons = new StackPanel { Orientation=Orientation.Horizontal, Children={cancel,save} };
            DockPanel.SetDock(buttons,Dock.Right);
            issue.VerticalAlignment=VerticalAlignment.Center;
            issue.Margin=new Thickness(0,0,12,0);
            var footer = new DockPanel { Children={buttons,issue} };
            footer.Margin = new Thickness(0, 12, 0, 0);
            DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
            categories.Width = 178;
            categories.Margin = new Thickness(0, 0, 13, 0);
            DockPanel.SetDock(categories, Dock.Left);
            var categoryScroll = new ScrollViewer { Content = categories, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            DockPanel.SetDock(categoryScroll, Dock.Left);
            root.Children.Add(categoryScroll);
            scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            var groupCard = Ui.Card(scroll, 2);
            groupCard.Margin = new Thickness(0);
            groupCard.Padding=new Thickness(4,6,6,6);
            root.Children.Add(groupCard);
            Content = new Border { Background = Ui.Brush("Background"), BorderThickness = new Thickness(1),
                BorderBrush = Ui.Brush("Edge"), CornerRadius=new CornerRadius(21), Padding = new Thickness(17), Child = root };

            accent = Ui.Entry(settings.Accent, L.T("accent.color"), 110);
            width = Ui.Entry(settings.Width.ToString(), L.T("panel.width"), 110);
            display = Screens(settings.PanelScreen, L.T("primary.monitor"));
            capture = Screens(settings.CaptureScreen, L.T("monitor.under.pointer"));
            hover = Check(L.T("open.when.hovering.over.the.ears"), settings.Hover);
            softwarePanel=Check(L.T("ui.software"),settings.SoftwarePanel);
            animations = Check(L.T("animate.the.cat.and.panel"), settings.Animate);
            startup = Check(L.T("start.when.i.sign.in.to"), settings.StartWithWindows);
            hideFullscreen = Check(L.T("hide.the.notch.over.full.screen"), settings.HideFullscreen);
            autoHide = Check(L.T("collapse.when.the.pointer.leaves"), settings.AutoHide);
            idleMotion = Check(L.T("idle.cat.animations"), settings.IdleMotion);
            followPointer = Check(L.T("follow.the.pointer.with.the.eyes"), settings.FollowPointer);
            hoverDelay = Number(settings.HoverDelay, L.T("open.delay"));
            closeDelay = Number(settings.CloseDelay, L.T("close.delay"));
            hideRest=Check(L.T("hide.the.idle.notch"),settings.HideRest || settings.CrownWidget==L.T("hide"));
            skipQuestions=Check(L.T("ui.fewer"),settings.SkipConfirmations);
            var general = Section(L.T("startup.and.behavior"), startup,
                Ui.Hint(settings.StartWithWindows && Platform.ReadStartup() != Platform.StartupCommand(Assembly.GetExecutingAssembly().Location)
                    ? L.T("the.startup.path.changed.save.settings")
                    : L.T("naro.starts.in.the.tray.and")),
                skipQuestions,Ui.Hint(L.T("ui.fewer.hint")),
                hideRest, Ui.Hint(L.T("move.the.pointer.to.the.center")), hover, Preset(L.T("open.delay.ms"), hoverDelay,"0","100","200","300","500","750","1000","2000","3000"),
                autoHide, Preset(L.T("collapse.delay.ms"), closeDelay,"0","150","300","500","700","1000","1500","2000","5000","10000"),
                Field(L.T("panel.monitor"), display), hideFullscreen,
                Ui.Hint(L.T("use.the.shortcut.or.tray.menu")));
            crownSize=Number(settings.CrownSize,L.T("notch.size"));
            zoom=Number(settings.Zoom,L.T("panel.scale"));
            widget.ItemsSource=new[]{"Кот","Часы","Погода","Музыка","Таймер","Загрузка","Батарея"}.Select(value => new SettingOption(value,L.LegacyLabel(value)));
            widget.SelectedValuePath = "Value";
            widget.SelectedValue=settings.CrownWidget=="Скрыть"?"Кот":settings.CrownWidget; widget.MinHeight=32;
            crownShape.ItemsSource = new[] { L.T("notch.shape.ears"), L.T("notch.shape.smooth") };
            crownShape.SelectedIndex = settings.SmoothCrown ? 1 : 0;
            System.Windows.Automation.AutomationProperties.SetName(crownShape, L.T("notch.shape"));
            motionMs = Number(settings.MotionMs, L.T("animation.duration"));
            followArtwork = Check(L.T("theme.artwork"), settings.FollowArtwork);
            spectrumSwitch=Check(L.T("rec.spectrum"),settings.ShowSpectrum);
            var interfaceSection = Section(L.T("appearance"),
                followArtwork, Ui.Hint(L.T("theme.artwork.hint")), spectrumSwitch,
                Palette(), ClockPicker(settings.ClockImage),
                Preset(L.T("panel.scale.65.145"),zoom,"65","75","80","86","90","100","110","125","145"),
                Preset(L.T("unscaled.width.440.800"), width,"440","480","520","566","600","640","720","800"),
                Preset(L.T("notch.size.65.175"),crownSize,"65","80","90","100","115","125","150","175"),
                Field(L.T("notch.shape"), crownShape),
                Field(L.T("idle.notch"),widget),

                animations, Preset(L.T("panel.animation.ms.120.1200"), motionMs,"120","180","250","360","450","600","900","1200"), idleMotion, followPointer, softwarePanel, Ui.Hint(L.T("ui.software.hint")));

            output = Ui.Entry(settings.Output, L.T("recordings.folder"));
            shotFolder=Ui.Entry(settings.ShotFolder??"",L.T("folders.shots"));
            videoFolder=Ui.Entry(settings.VideoFolder??"",L.T("video"));
            recorderFolder=Ui.Entry(settings.RecorderFolder??"",L.T("rec.rec"));
            dictationFolder=Ui.Entry(settings.DictationFolder??"",L.T("folders.voice"));
            fps = Ui.Entry(settings.Fps.ToString(), L.T("frames.per.second"), 110);
            size = Ui.Entry(settings.VideoWidth.ToString(), L.T("resolution.limit"), 110);
            language = Ui.Entry(settings.OcrLanguage, L.T("ocr.language"), 110);
            string[] installed;
            try { installed = Capture.OcrLanguages(); }
            catch { installed = new string[0]; }
            saveShots = Check(L.T("save.screenshots.as.png"), settings.SaveShots);
            copyShots = Check(L.T("copy.screenshots.to.the.clipboard"), settings.CopyShots);
            hideRecording = Check(L.T("hide.the.notch.while.recording"), settings.HideRecording);
            recordCursor = Check(L.T("show.the.pointer.in.recordings"), settings.RecordCursor);
            shotDelay = Number(settings.ShotDelay, L.T("screenshot.delay"));
            format.ItemsSource=new[]{"MP4","MKV","AVI"}; format.SelectedItem=settings.Format;
            quality.ItemsSource=new[]{L.T("compact"),L.T("high"),L.T("maximum")}; quality.SelectedIndex=Math.Max(0,Math.Min(2,settings.Quality));
            recordPanel=Check(L.T("rec.indicator"),settings.ShowRecordingPanel);
            var captureSection = Section(L.T("capture"), saveShots, copyShots, recordCursor, hideRecording,recordPanel,Ui.Hint(L.T("rec.indicator.hint")),
                Ui.Hint(L.T("use.the.recording.shortcut.or.naro")),
                Preset(L.T("screenshot.delay.s.0.10"), shotDelay,"0","1","2","3","5","10"),
                Ui.Caption("folder",L.T("folders.title")),Ui.Hint(L.T("folders.hint")),
                FolderRow("folders.root",output),FolderRow("folders.shots",shotFolder),FolderRow("video",videoFolder),
                FolderRow("rec.rec",recorderFolder),FolderRow("folders.voice",dictationFolder),
                Field(L.T("capture.monitor"), capture),
                Field(L.T("silent.video"), format), Field(L.T("quality"),quality),
                Ui.Hint(ScreenRecorder.EncoderPath()==null ? L.T("mp4.and.mkv.require.ffmpeg.exe") : "MP4 / MKV · H.264     AVI · MJPEG"),
                Preset(L.T("frame.rate.5.60"), fps,"5","10","15","24","25","30","48","50","60"),
                Preset(L.T("long.edge.px.480.3840"), size,"480","720","1280","1600","1920","2560","3840"),
                Preset(L.T("ocr.language.blank.uses.the.windows"), language,new[]{""}.Concat(installed).ToArray()),
                Ui.Hint(installed.Length == 0 ? L.T("no.ocr.languages.installed.in.windows") : L.T("available.in.windows") + string.Join(", ", installed)));

            api = Ui.Entry(settings.ApiBase, L.T("api.endpoint"));
            model = Ui.Entry(settings.VoiceModel, L.T("dictation.model"));
            voiceLanguage = Ui.Entry(settings.VoiceLanguage, L.T("dictation.language"), 110);
            secret = new PasswordBox { Password = settings.ReadKey(), Margin = new Thickness(0, 0, 6, 6) };
            secret.PasswordChanged+=(s,e)=>keyEdited=true;
            System.Windows.Automation.AutomationProperties.SetName(secret, L.T("dictation.api.key"));
            askTranscript=Check(L.T("media.ask"),settings.AskTranscriptOptions);
            transcriptFormat=new ComboBox{ItemsSource=new[]{L.T("media.auto"),"TXT","SRT","VTT"},SelectedIndex=Math.Max(0,Math.Min(3,settings.TranscriptFormat))};
            var voiceSection = Section(L.T("dictation"), Field(L.T("dictation.key.optional"), secret),
                Field(L.T("api.endpoint"), api), Field(L.T("model"), model),
                Preset(L.T("speech.language.e.g.ru.or"), voiceLanguage,"","ru","en","uk","de","fr","it","es","zh","ja"),
                askTranscript,Field(L.T("rec.format"),transcriptFormat),Ui.Hint(L.T("media.clip")),
                SpeechOptions(settings),DictationGuide());

            layout = Check(L.T("keyboard.layout.changes"), settings.NotifyLayout);
            geoVpn = Check(L.T("vpn.exit.country.by.ip.via"),settings.GeoVpn);
            devices = Check(L.T("device.connections.and.disconnections"), settings.NotifyDevice);
            power = Check(L.T("power.and.wake.events"), settings.NotifyPower);
            catSound=Check(L.T("general.notification.sounds"), settings.CatSound);
            sound = Check(L.T("timer.and.reminder.sounds"), settings.NotificationSound);
            quiet = Check(L.T("do.not.disturb"), settings.Quiet);
            noticeCat = Check(L.T("notice.cat"), settings.NoticeCat);
            notifyVpn = Check(L.T("notice.vpn"), settings.NotifyVpn);
            noticeSeconds = Number(settings.NoticeSeconds, L.T("notification.duration"));
            downloadAlerts=Check(L.T("new.files.in.downloads"),settings.NotifyDownloads);
            var notificationSection = Section(L.T("notifications"), quiet,
                Ui.Hint(L.T("do.not.disturb.shows.only.timers")),
                Preset(L.T("display.duration.s.2.30"), noticeSeconds,"2","3","5","7","10","15","20","30"), noticeCat, notifyVpn, layout, devices, power, downloadAlerts, sound, catSound);
            var sounds=Section(L.T("notification.sounds"),Ui.Hint(L.T("timer.and.reminder.sounds.have.a")));
            for(int index=0;index<tones.Length;index++){
                var choice=tones[index]=new ComboBox{ItemsSource=Chirp.Names,SelectedIndex=Chirp.Tone(settings,index),MinHeight=30,Width=162};
                var sample=Ui.IconButton("\uE768",L.T("preview"),()=>Chirp.Play(choice.SelectedIndex,true));
                sample.Margin=new Thickness(6,0,0,0);
                var line=new DockPanel{Margin=new Thickness(0,0,0,9)};
                DockPanel.SetDock(sample,Dock.Right);line.Children.Add(sample);
                DockPanel.SetDock(choice,Dock.Right);line.Children.Add(choice);
                var caption=Ui.Text(Chirp.Groups[index]);caption.VerticalAlignment=VerticalAlignment.Center;
                line.Children.Add(caption);sounds.Children.Add(line);
            }

            clipboard = Check(L.T("keep.clipboard.history"), settings.Clipboard);
            afterDrag = Check(L.T("remove.shelf.copy.after.successful.drag"), settings.RemoveAfterDrag);
            limit = Ui.Entry(settings.HistoryLimit.ToString(), L.T("history.limit"), 110);
            trackImages = Check(L.T("keep.images"), settings.TrackImages);
            trackFiles = Check(L.T("keep.file.paths"), settings.TrackFiles);
            closeAfterCopy = Check(L.T("collapse.after.copying.from.history"), settings.CloseAfterCopy);
            wrapText = Check(L.T("wrap.long.lines"), settings.WrapText);
            editorSize = Number(settings.EditorSize, L.T("text.size"));
            timerMinutes = Number(settings.TimerMinutes, L.T("timer.duration"));
            reminderMinutes = Number(settings.ReminderMinutes, L.T("reminder.time"));
            var workSection = Section(L.T("clipboard.and.shelf"), clipboard, trackImages, trackFiles, closeAfterCopy,
                Preset(L.T("history.limit.10.100"), limit,"10","20","30","50","75","100"), afterDrag);
            translationDirection=new ComboBox{ItemsSource=new[]{L.T("win.autolang"),"RU → EN","EN → RU"},SelectedIndex=Math.Max(0,Math.Min(2,settings.TranslationDirection))};
            translationService=new ComboBox{ItemsSource=new[]{"MyMemory · api.mymemory.translated.net","LibreTranslate · 127.0.0.1:5000","Ollama · 127.0.0.1:11434"},SelectedIndex=settings.UseOllama?2:settings.LocalTranslation?1:0};
            ollama=Ui.Entry(settings.OllamaModel??"qwen3.5:9b",L.T("tr.engine"));
            var modelRow=Field(L.T("tr.engine"),ollama);
            var instructions=Ui.Hint(L.T("tr.service"));
            instructions.TextWrapping=TextWrapping.Wrap;
            allowTranslation=Check(L.T("win.allow"),settings.AllowMyMemory);
            allowTranslation.IsEnabled=!settings.LocalTranslation;
            Action showProvider=()=>{
                allowTranslation.Visibility=translationService.SelectedIndex==0?Visibility.Visible:Visibility.Collapsed;
                allowTranslation.IsEnabled=translationService.SelectedIndex==0;
                modelRow.Visibility=translationService.SelectedIndex==2?Visibility.Visible:Visibility.Collapsed;
                instructions.Visibility=translationService.SelectedIndex!=0?Visibility.Visible:Visibility.Collapsed;
            };
            translationService.SelectionChanged+=(s,e)=>showProvider();
            showProvider();
            var toolsSection = Section(L.T("tools"),Field(L.T("win.service"),translationService),allowTranslation,modelRow,instructions,
                Field(L.T("win.direction"),translationDirection), Preset(L.T("notes.and.editor.text.size.12"), editorSize,"12","13","14","15","16","18","20","22","24"), wrapText,
                Preset(L.T("default.timer.min"), timerMinutes,"1","3","5","10","15","20","25","30","45","60","90","120"), Preset(L.T("new.reminder.offset.min"), reminderMinutes,"5","10","15","30","60","120","180","720","1440","2880","10080"));

            city = Ui.Entry(settings.City, L.T("weather.city"));
            ping = Ui.Entry(settings.PingHost, L.T("ping.host"));
            vpn = Ui.Entry(settings.Vpn, L.T("vpn.profile.name"));
            telemetry = Check(L.T("show.system.load"), settings.Telemetry);
            showWeather = Check(L.T("show.weather.in.overview"), settings.ShowWeather);
            vpnClient.ItemsSource = new[] { new SettingOption("Авто",L.T("auto")), new SettingOption("Happ","Happ"), new SettingOption("Windows","Windows") };
            vpnClient.SelectedValuePath = "Value";
            vpnClient.SelectedValue = settings.VpnClient;
            vpnClient.MinHeight = 32;
            var system = Section(L.T("system"), showWeather, Preset(L.T("weather.city"), city,"Москва","Санкт-Петербург","Казань","Екатеринбург","Новосибирск","Минск","Алматы"), Preset(L.T("icmp.ping.host"), ping,"1.1.1.1","8.8.8.8","9.9.9.9","ya.ru"),
                Field(L.T("vpn.auto.prefers.happ.when.no"), vpnClient),
                geoVpn,Preset(L.T("windows.vpn.profile"), vpn,new[]{""}.Concat(profiles.Select(p=>p.Name)).ToArray()),
                Ui.Hint(profiles.Length > 0 ? L.T("available") + string.Join(", ", profiles.Select(profile => profile.Name)) :
                    L.T("leave.blank.to.select.the.active")), telemetry);

            var hotkeySection = Section(L.T("keyboard.shortcuts"),
                Ui.Hint(L.T("select.a.field.and.press.a")));
            var names = new Dictionary<string, string> {
                { "panel", L.T("panel") }, { "shot", L.T("area.screenshot.2") }, { "shotFull", L.T("capture.full.shot") },
                { "video", L.T("screen.recording.2") }, { "videoArea", L.T("capture.area.video") },
                { "voice", L.T("dictation") }, { "ocr", L.T("text.from.area") }, { "qr", L.T("qr.code") },
                { "clipboard", L.T("clipboard.3") }, { "shelf", L.T("shelf") }, { "search", L.T("search") },
                { "gameping", L.T("game.ping.area") },
                {"color",L.T("win.color")},{"ruler",L.T("win.ruler")},{"top",L.T("win.top")},{"translate",L.T("win.translate")},{"previewFile",L.T("preview.title")}
            };
            foreach (var item in Settings.DefaultHotkeys())
            {
                string text;
                settings.Hotkeys.TryGetValue(item.Key, out text);
                var entry = Ui.Entry(text, names[item.Key], 175);
                entry.IsReadOnly=true;
                entry.IsReadOnlyCaretVisible=false;
                entry.ContextMenu=null;
                entry.Cursor=Cursors.Hand;
                entry.Tag=L.T("unassigned");
                entry.GotKeyboardFocus+=(s,e)=>{entry.SelectAll();entry.Tag=L.T("press.keys");};
                entry.LostKeyboardFocus+=(s,e)=>entry.Tag=L.T("unassigned");
                entry.PreviewKeyDown += (s, e) =>
                {
                    var pressed = e.Key == Key.System ? e.SystemKey : e.Key;
                    var mods = Keyboard.Modifiers;
                    if(pressed==Key.Escape || pressed==Key.Tab)return;
                    e.Handled=true;
                    if(mods==ModifierKeys.None && (pressed==Key.Back || pressed==Key.Delete)){entry.Clear();return;}
                    string candidate = (mods.HasFlag(ModifierKeys.Control) ? "Ctrl+" : "") +
                        (mods.HasFlag(ModifierKeys.Alt) ? "Alt+" : "") + (mods.HasFlag(ModifierKeys.Shift) ? "Shift+" : "") +
                        (mods.HasFlag(ModifierKeys.Windows) ? "Win+" : "") + pressed;
                    uint mask, code;
                    if (!Platform.ParseHotkey(candidate, out mask, out code)) return;
                    entry.Text = candidate;
                    entry.SelectAll();
                    e.Handled = true;
                };
                var key = item.Key;
                keys.Add(key, entry);
                hotkeySection.Children.Add(Field(names[key], entry));
            }
            hotkeySection.Children.Add(Ui.Row(Ui.Button(L.T("restore.default.shortcuts"), () =>
            {
                foreach (var item in Settings.DefaultHotkeys()) keys[item.Key].Text = item.Value;
            })));

            interfaceLanguage.ItemsSource = new[] { new SettingOption("ru", "Русский"), new SettingOption("en", "English") };
            interfaceLanguage.SelectedValuePath = "Value";
            interfaceLanguage.SelectedValue = L.Normalize(settings.InterfaceLanguage);
            System.Windows.Automation.AutomationProperties.SetName(interfaceLanguage,L.T("interface.language"));
            general.Children.Insert(1, Field(L.T("interface.language"), interfaceLanguage));
            general.Children.Insert(2, Ui.Hint(L.T("language.restart.hint")));
            autoUpdate=Check(L.T("up.auto"),!settings.DisableUpdates);
            general.Children.Add(autoUpdate);
            AddCategory("general", general);
            AddCategory("appearance", interfaceSection);
            AddCategory("capture", captureSection);
            AddCategory("dictation", voiceSection);
            AddCategory("shortcuts", hotkeySection);
            AddCategory("notifications", notificationSection);
            AddCategory("sounds",sounds);
            AddCategory("clipboard.and.shelf", workSection);
            AddCategory("tools", toolsSection);
            AddCategory("system", system);
            AddCategory("overlay",HudOptions(settings));
            AddCategory("about", LicensePage());
            AddCategory("ext.extensions", ExtensionsPage());
            AddCategory("lan.title", LanSettings(settings));
            ShowCategory("general");
            idleMotion.IsEnabled = followPointer.IsEnabled = animations.IsChecked == true;
            animations.Click += (s, e) => idleMotion.IsEnabled = followPointer.IsEnabled = animations.IsChecked == true;
            Action updateDelays=()=>{
                ((FrameworkElement)hoverDelay.Parent).IsEnabled=hover.IsChecked==true || hideRest.IsChecked==true;
                ((FrameworkElement)closeDelay.Parent).IsEnabled=autoHide.IsChecked==true;
                ((FrameworkElement)motionMs.Parent).IsEnabled=animations.IsChecked==true;
            };
            updateDelays();
            foreach(var option in new[]{hover,hideRest,autoHide,animations})option.Click+=(s,e)=>updateDelays();
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
        }

        private void AddCategory(string name, StackPanel section)
        {
            groups.Add(name, section);
            var button = Ui.Button(L.T(name), () => ShowCategory(name));
            string[] glyphs={"settings","color","shot","voice","keyboard","bell","volume","clipboard","work","system","chart","notes","download","network"};
            var icon=Surface.Glyph(glyphs[categories.Children.Count],"Muted",17);
            icon.Margin=new Thickness(5,0,12,0);
            button.Padding=new Thickness(6,3,5,3);
            var label=Ui.Text(L.T(name),13);
            label.VerticalAlignment=VerticalAlignment.Center;
            button.Content=new StackPanel { Orientation=Orientation.Horizontal, Children={icon,label} };
            button.Tag=name;
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            button.MinHeight = 32;
            button.Margin = new Thickness(0,0,0,2);
            categories.Children.Add(button);
        }

        internal void ShowCategory(string name)
        {
            name = L.LegacyKey(name);
            foreach (Button button in categories.Children)
            {
                bool active = (string)button.Tag == name;
                if (active && button.IsLoaded) button.BringIntoView();
                var text=(TextBlock)((Panel)button.Content).Children[1];
                text.FontWeight=active?FontWeights.SemiBold:FontWeights.Normal;
                text.SetResourceReference(TextBlock.ForegroundProperty,active?"Ink":"Muted");
                button.SetResourceReference(Control.ForegroundProperty, active ? "Accent" : "Muted");
                button.SetResourceReference(Control.BackgroundProperty, active ? "AccentSurface" : "Background");
                button.BorderBrush = Brushes.Transparent;
            }
            scroll.Content = groups[name];
            scroll.ScrollToTop();
        }

        private static TextBox Number(int value, string name)
        {
            return Ui.Entry(value.ToString(), name, 85);
        }

        private static StackPanel Section(string title, params UIElement[] fields)
        {
            var heading=Ui.Text(title,19,"Ink",true);
            heading.Margin=new Thickness(0,0,0,12);
            var stack = Ui.Stack(heading);
            stack.Margin = new Thickness(14, 14, 14, 16);
            stack.Background = Brushes.Transparent;
            foreach (UIElement field in fields) stack.Children.Add(field);
            return stack;
        }

        private Panel FolderRow(string title,TextBox field)
        {
            var choose=Ui.Button("…",()=>{
                using(var dialog=new Forms.FolderBrowserDialog{Description=L.T(title),
                    SelectedPath=Directory.Exists(field.Text)?field.Text:Store.MediaFolder(new Settings{Output=output.Text})})
                    if(dialog.ShowDialog()==Forms.DialogResult.OK)field.Text=dialog.SelectedPath;
            });
            choose.ToolTip=L.T("choose.folder");
            var reset=Ui.Button("×",()=>field.Clear());
            reset.ToolTip=L.T("folders.reset");
            foreach(var button in new[]{reset,choose}){
                button.Width=32;button.Padding=new Thickness(0);
                button.Margin=new Thickness(5,0,0,6);
                System.Windows.Automation.AutomationProperties.SetName(button,L.T(title)+" · "+button.ToolTip);
                DockPanel.SetDock(button,Dock.Right);
            }
            field.Tag=field==output?Store.MediaFolder(new Settings()):L.T("folders.root");
            return Field(L.T(title),new DockPanel{Children={reset,choose,field}});
        }

        private static Panel Field(string title, UIElement field)
        {
            var label = Ui.Hint(title);
            label.Margin = new Thickness(0, 2, 0, 4);
            if (field is TextBox && !double.IsNaN(((TextBox)field).Width))
            {
                var row = new DockPanel();
                label.Margin = new Thickness(0, 0, 10, 4);
                label.VerticalAlignment = VerticalAlignment.Center;
                DockPanel.SetDock(field, Dock.Right);
                row.Children.Add(field);
                row.Children.Add(label);
                return row;
            }
            return Ui.Stack(label, field);
        }

        private static CheckBox Check(string text, bool value) { return new CheckBox { Content = text, IsChecked = value }; }

        private sealed class ScreenChoice
        {
            public string Name, Title;
            public override string ToString() { return Title; }
        }

        private static ComboBox Screens(string active, string placeholder)
        {
            var combo = new ComboBox { Margin = new Thickness(0, 0, 6, 8), MinHeight = 30 };
            combo.Items.Add(new ScreenChoice { Name = null, Title = placeholder });
            int count = 0;
            foreach (Forms.Screen screen in Forms.Screen.AllScreens)
            {
                combo.Items.Add(new ScreenChoice
                {
                    Name = screen.DeviceName,
                    Title = L.T("monitor.description", ++count, screen.Bounds.Width, screen.Bounds.Height, screen.Primary ? L.T("primary") : "")
                });
            }
            combo.SelectedItem = combo.Items.Cast<ScreenChoice>().FirstOrDefault(item => item.Name == active);
            if (combo.SelectedIndex < 0) combo.SelectedIndex = 0;
            return combo;
        }

        private void Locate(TextBox field)
        {
            DependencyObject owner = field;
            while (owner != null && !groups.ContainsValue(owner as StackPanel)) owner = LogicalTreeHelper.GetParent(owner);
            if (owner != null) ShowCategory(groups.First(pair => pair.Value == owner).Key);
            if(field==accent)((StackPanel)((FrameworkElement)field.Parent).Parent).Visibility=Visibility.Visible;
            scroll.UpdateLayout();
            field.BringIntoView();
            field.Focus();
            field.SelectAll();
        }

        private int Range(TextBox field, int min, int max, string label)
        {
            int value;
            if (int.TryParse(field.Text.Trim(), out value) && value >= min && value <= max) return value;
            Locate(field);
            throw new ArgumentException(L.T("preferences.number.range", label, min, max));
        }

        internal static bool SameService(string previous,string next){
            Uri first,second;
            return Uri.TryCreate(previous,UriKind.Absolute,out first) && Uri.TryCreate(next,UriKind.Absolute,out second)
                && first.Scheme==second.Scheme && first.Authority==second.Authority;
        }
        private void Save()
        {
            try
            {
                if(localSpeech.IsChecked==true && (!current.LocalSpeech || current.LocalModel!=(string)localModel.SelectedItem) && !new EnginePackage((string)localModel.SelectedItem).Ready) {
                    ShowCategory("dictation");throw new IOException(L.T("ext.absent"));
                }
                if(localSpeech.IsChecked==true && (string)localModel.SelectedItem=="TinyASR"){
                    try{TinySpeech.Language(voiceLanguage.Text);}
                    catch(ArgumentException){ShowCategory("dictation");Locate(voiceLanguage);throw;}
                }
                string color = AccentHex();
                if (color==null)
                    { Locate(accent); throw new ArgumentException(L.T("enter.the.accent.color.as.rrggbb")); }
                foreach(var field in new[]{output,shotFolder,videoFolder,recorderFolder,dictationFolder}){
                    string path=field.Text.Trim();
                    if(path=="")continue;
                    try{
                        if(!System.Text.RegularExpressions.Regex.IsMatch(path,@"^(?:[a-zA-Z]:[\\/]|\\\\[^\\]+\\[^\\]+)") ||
                            path.IndexOfAny(new[]{'*','?'})>=0 || File.Exists(path))throw new ArgumentException();
                        field.Text=Path.GetFullPath(path);
                    }catch(Exception){Locate(field);throw new ArgumentException(L.T("enter.the.full.path.to.the.2"));}
                }
                if (Uri.CheckHostName(ping.Text.Trim()) == UriHostNameType.Unknown)
                    { Locate(ping); throw new ArgumentException(L.T("enter.a.hostname.or.ip.address")); }
                try { NetworkServices.TranscriptionUri(api.Text.Trim()); }
                catch (ArgumentException) { Locate(api); throw; }
                if (string.IsNullOrWhiteSpace(model.Text)) { Locate(model); throw new ArgumentException(L.T("enter.a.dictation.model")); }
                if (!string.IsNullOrWhiteSpace(voiceLanguage.Text) &&
                    !System.Text.RegularExpressions.Regex.IsMatch(voiceLanguage.Text.Trim(), @"^[a-zA-Z]{2}$"))
                    { Locate(voiceLanguage); throw new ArgumentException(L.T("enter.a.two.letter.speech.language")); }
                if (!string.IsNullOrWhiteSpace(language.Text) &&
                    !Capture.OcrLanguages().Contains(language.Text.Trim(), StringComparer.OrdinalIgnoreCase))
                    { Locate(language); throw new ArgumentException(L.T("choose.an.ocr.language.installed.in")); }
                var map = new Dictionary<string, string>();
                var used = new HashSet<ulong>();
                foreach (var item in keys)
                {
                    uint mods, code;
                    string value = item.Value.Text.Trim();
                    if (!Platform.ParseHotkey(value, out mods, out code) || (code != 0 && !used.Add(((ulong)mods << 32) | code)))
                    {
                        Locate(item.Value);
                        throw new ArgumentException(L.T("invalid.or.duplicate.shortcut") + value);
                    }
                    map.Add(item.Key, value);
                }
                if (copyShots.IsChecked != true && saveShots.IsChecked != true)
                {
                    ShowCategory("capture");
                    throw new ArgumentException(L.T("choose.whether.to.copy.screenshots.save"));
                }
                if(lanPin.Password.Length!=0 && !System.Text.RegularExpressions.Regex.IsMatch(lanPin.Password,"^[0-9]{6}$"))
                    throw new ArgumentException(L.T("lan.recpin"));
                var next = new Settings
                {
                    ShowRecordingPanel=recordPanel.IsChecked==true,ShowSpectrum=spectrumSwitch.IsChecked==true,
                    SkipConfirmations=skipQuestions.IsChecked==true,AskTranscriptOptions=askTranscript.IsChecked==true,
                    TranscriptFormat=transcriptFormat.SelectedIndex,TranslationDirection=translationDirection.SelectedIndex,
                    LocalTranslation=translationService.SelectedIndex!=0,UseOllama=translationService.SelectedIndex==2,OllamaModel=ollama.Text.Trim(),AllowMyMemory=allowTranslation.IsChecked==true,
                    RecordAudio=current.RecordAudio,SoundSource=current.SoundSource,SoundInput=current.SoundInput,SoundOutput=current.SoundOutput,
                    LocalSpeech=localSpeech.IsChecked==true,LocalModel=(string)localModel.SelectedItem,
                    LanMode=lanMode.SelectedIndex,LanPin=lanPin.Password,
                    CrownSize=Range(crownSize,65,175,L.T("notch")), Zoom=Range(zoom,65,145,L.T("scale")),
                    InterfaceLanguage = L.Normalize(interfaceLanguage.SelectedValue as string),
                    SmoothCrown = crownShape.SelectedIndex == 1,
                    CrownWidget=widget.SelectedValue as string, MotionMs = Range(motionMs,120,1200,L.T("animation")),
                    HoverDelay = Range(hoverDelay, 0, 3000, L.T("open")),
                    CloseDelay = Range(closeDelay, 0, 10000, L.T("collapse")),
                    NoticeCat = noticeCat.IsChecked == true, NotifyVpn = notifyVpn.IsChecked == true,
                    NoticeSeconds = Range(noticeSeconds, 2, 30, L.T("notifications")),
                    ShotDelay = Range(shotDelay, 0, 10, L.T("screenshot.delay")),
                    TimerMinutes = Range(timerMinutes, 1, 1440, L.T("timer")),
                    ReminderMinutes = Range(reminderMinutes, 1, 10080, L.T("reminder")),
                    EditorSize = Range(editorSize, 12, 24, L.T("text.size")),
                    HideFullscreen = hideFullscreen.IsChecked == true, HideRecording = hideRecording.IsChecked == true,
                    AutoHide = autoHide.IsChecked == true, IdleMotion = idleMotion.IsChecked == true,
                    FollowPointer = followPointer.IsChecked == true, Quiet = quiet.IsChecked == true,
                    ShowWeather = showWeather.IsChecked == true, TrackImages = trackImages.IsChecked == true,
                    TrackFiles = trackFiles.IsChecked == true, CloseAfterCopy = closeAfterCopy.IsChecked == true,
                    SaveShots = saveShots.IsChecked == true, CopyShots = copyShots.IsChecked == true,
                    RecordCursor = recordCursor.IsChecked == true, 
                    WrapText = wrapText.IsChecked == true,
                    FollowArtwork = followArtwork.IsChecked == true, ClockImage=clockImage, Accent = color, Width = Range(width, 440, 800, L.T("panel.width")),
                    PanelScreen = ((ScreenChoice)display.SelectedItem).Name, CaptureScreen = ((ScreenChoice)capture.SelectedItem).Name,
                    HideRest=hideRest.IsChecked==true, Hover = hover.IsChecked == true, Animate = animations.IsChecked == true, SoftwarePanel=softwarePanel.IsChecked==true, StartWithWindows = startup.IsChecked == true,
                    Clipboard = clipboard.IsChecked == true, HistoryLimit = Range(limit, 10, 100, L.T("history.limit")),
                    NotifyDownloads=downloadAlerts.IsChecked==true, DisableUpdates=autoUpdate.IsChecked!=true, NotifyLayout = layout.IsChecked == true, Tones=tones.Select(t=>t.SelectedIndex).ToArray(), GeoVpn=geoVpn.IsChecked==true,
                    NotifyDevice = devices.IsChecked == true, NotifyPower = power.IsChecked == true, CatSound=catSound.IsChecked==true, NotificationSound = sound.IsChecked == true,
                    Telemetry = telemetry.IsChecked == true, RemoveAfterDrag = afterDrag.IsChecked == true, City = city.Text.Trim(),
                    VpnClient = vpnClient.SelectedValue as string, Vpn = vpn.Text.Trim(), PingHost = ping.Text.Trim(), Output = output.Text.Trim(),
                    ShotFolder=shotFolder.Text.Trim(),VideoFolder=videoFolder.Text.Trim(),RecorderFolder=recorderFolder.Text.Trim(),DictationFolder=dictationFolder.Text.Trim(),
                    Format=format.SelectedItem as string, Quality=quality.SelectedIndex,
                    Fps = Range(fps, 5, 60, L.T("frames.per.second")), VideoWidth = Range(size, 480, 3840, L.T("video.long.edge")),
                    OcrLanguage = language.Text.Trim(), VoiceLanguage = voiceLanguage.Text.Trim().ToLowerInvariant(),
                    VoiceModel = model.Text.Trim(), ApiBase = api.Text.Trim(), Hotkeys = map
                };
                if (NetworkServices.TranscriptionUri(next.ApiBase).IsLoopback)
                {
                    if (keyEdited) next.SetKey(secret.Password);
                    else next.ProtectedKey = current.ProtectedKey;
                }
                else if(!keyEdited && !string.IsNullOrEmpty(secret.Password) && secret.Password==current.ReadKey() &&
                   !SameService(current.ApiBase,next.ApiBase)){
                    ShowCategory("dictation");secret.Clear();secret.Focus();
                    throw new ArgumentException(L.T("the.service.address.changed.enter.a"));
                }
                else if (secret.Password == current.ReadKey()) next.ProtectedKey = current.ProtectedKey;
                else next.SetKey(secret.Password);
                SaveHud(next);
                TryApply(next);
                DialogResult = true;
            }
            catch (Exception e) { issue.Text = e.Message; }
        }
    }
}
