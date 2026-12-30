using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Ellipse = System.Windows.Shapes.Ellipse;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("Naro")]
[assembly: AssemblyCopyright("Copyright © 2026 AlexG · GPL-3.0-only")]
[assembly: AssemblyDescription("Naro desktop assistant")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]
[assembly: AssemblyInformationalVersion("1.2")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace Naro
{
    internal static class Program
    {
        internal static readonly string Version = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion;

        private static string OtherBuild()
        {
            using (var current = Process.GetCurrentProcess())
            foreach (var other in Process.GetProcessesByName(current.ProcessName))
            using (other)
            {
                try
                {
                    if (other.Id == current.Id || other.SessionId != current.SessionId) continue;
                    string path = other.MainModule.FileName;
                    if (!string.Equals(path, Assembly.GetExecutingAssembly().Location, StringComparison.OrdinalIgnoreCase)
                        && FileVersionInfo.GetVersionInfo(path).ProductVersion != Version)
                        return path;
                }
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
                catch (IOException) { }
            }
            return null;
        }

        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Length == 3 && args[0] == "--check-language") return NaroWindow.ProbeLanguage(args[1], args[2]);
            if (args.Length == 2 && args[0] == "--test-lan") return SelfTest.TestLan(args[1]);
            if (args.Length == 3 && args[0] == "--test-extension") return SelfTest.TestMediaExtension(args[1],args[2]);
            if (args.Length == 2 && args[0] == "--self-test") return SelfTest.Run(args[1]);
            using (var mutex = new Mutex(false, "Local\\Naro.Desktop.1"))
            {
                bool owner;
                try { owner = mutex.WaitOne(0); }
                catch (AbandonedMutexException) { owner = true; }
                if (!owner)
                {
                    string other = args.Contains("--quiet") ? null : OtherBuild();
                    if (other != null)
                    {
                        var store = new Store(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Naro"));
                        L.Use(store.Read<Settings>("settings.json").InterfaceLanguage);
                        MessageBox.Show(L.T("another.build.running", other, Version), "Naro " + Version,
                            MessageBoxButton.OK, MessageBoxImage.Information);
                        return 0;
                    }
                    try { using (var show = EventWaitHandle.OpenExisting("Local\\Naro.Desktop.Show.1")) show.Set(); }
                    catch (WaitHandleCannotBeOpenedException) { }
                    return 0;
                }
                try
                {
                    var app = StartApplication();
                    using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\Naro.Desktop.Show.1"))
                    {
                        var main = new NaroWindow(show, args.Contains("--quiet"));
                        app.MainWindow = main;
                        return app.Run(main);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, L.T("naro.startup.error"), MessageBoxButton.OK, MessageBoxImage.Error);
                    return 1;
                }
                finally { mutex.ReleaseMutex(); }
            }
        }

        internal static Application StartApplication()
        {
            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            using (Stream stream = typeof(Program).Assembly.GetManifestResourceStream("Naro.Theme.xaml"))
                application.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(stream));
            return application;
        }
    }

    internal sealed partial class NaroWindow : Window
    {
        private readonly Store store;
        private readonly bool testMode;
        private Settings settings;
        private readonly Workspace data;
        private readonly ClipboardHistory clipboard;
        private readonly FileShelf shelf;
        private readonly Hardware hardware = new Hardware();
        private readonly NetworkServices network = new NetworkServices();
        private readonly Stopwatch stopwatch = new Stopwatch();
        private readonly DispatcherTimer pulse, seconds, save, clipDelay;
        private readonly EventWaitHandle showSignal;
        private readonly Forms.NotifyIcon tray;
        private System.Drawing.Icon trayIcon;
        private readonly Border body, statusBar;
        private readonly DockPanel panelContent;
        private readonly Button notch, settingsButton;
        private readonly ToggleButton pin;
        private readonly CatNotch cat = new CatNotch();
        private readonly TextBlock status, mode;
        private readonly Ellipse modeDot = new Ellipse { Width = 7, Height = 7 };
        private readonly UniformGrid tabs;
        private readonly StackPanel logoRow;
        private readonly StackPanel headerActions;
        private double crownHitWidth=150,actionWidth=206;
        private DateTime networkChangedAt;
        private readonly ScrollViewer content;
        private readonly Dictionary<int, string> hotkeys = new Dictionary<int, string>();
        private readonly List<MonitorView> monitors = new List<MonitorView>();
        private HwndSource source;
        private IntPtr handle, devices;
        private bool expanded, capturing, quitting, dirty, systemBusy, vpnToggling;
        private bool voiceProcessing, shelfBusy, weatherPending, netPending;
        private int dialogDepth;
        private DateTime manualOpenUntil, statusUntil;
        private bool waitForExit, overlayHidden;
        private string renderedWork;
        private DateTime hoverAt, leaveAt, suppressHover, nextBlink, lastDevice, lastSettingsError;
        private DateTime lastSystemCheck, lastHardware, lastWeather, lastLayoutCheck;
        private long layoutId;
        private string currentPage = "home", workPage = "notes", systemPage = "controls";
        private string layout, vpnState, vpnFingerprint;
        private BluetoothState bluetooth = BluetoothState.Checking;
        private string[] weather;
        private string weatherError, pingResult, speedResult, captureResult, capturePath;
        private Button videoButton, voiceButton, voiceTrigger;
        private TextBlock weatherLabel, weatherTemp, weatherDetails, pingLabel, speedLabel, layoutLabel, vpnLabel, bluetoothLabel, timerLabel, stopwatchLabel;
        private TextBox resultBox;
        private ListBox recents, activityList;
        private Clip lastClip;
        private double[] metrics = { -1, -1, -1, -1 };
        private Platform.VpnProfile[] profiles = new Platform.VpnProfile[0];
        private ScreenRecorder video;
        private VoiceRecorder voice;


        public NaroWindow(EventWaitHandle showSignal, bool quiet, string testRoot = null)
        {
            this.showSignal = showSignal;
            testMode = testRoot != null;
            store = new Store(testRoot ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Naro"));
            settings = store.Read<Settings>("settings.json");
            settings.InterfaceLanguage = L.Normalize(settings.InterfaceLanguage);
            L.Use(settings.InterfaceLanguage);
            vpnState = L.T("checking");
            settings.CompleteHotkeys();
            settings.UpgradeCaptureFolders();
            settings.HoverDelay = Math.Max(0, Math.Min(3000, settings.HoverDelay));
            settings.CloseDelay = Math.Max(0, Math.Min(10000, settings.CloseDelay));
            settings.NoticeSeconds = Math.Max(2, Math.Min(30, settings.NoticeSeconds));
            settings.EditorSize = Math.Max(12, Math.Min(24, settings.EditorSize));
            settings.ShotDelay = Math.Max(0, Math.Min(10, settings.ShotDelay));
            settings.TimerMinutes = Math.Max(1, Math.Min(1440, settings.TimerMinutes));
            settings.ReminderMinutes = Math.Max(1, Math.Min(10080, settings.ReminderMinutes));
            settings.Width = Math.Max(440, Math.Min(800, settings.Width));
            settings.HistoryLimit = Math.Max(10, Math.Min(100, settings.HistoryLimit));
            settings.Fps = Math.Max(5, Math.Min(60, settings.Fps));
            settings.VideoWidth = Math.Max(480, Math.Min(3840, settings.VideoWidth));
            if(settings.CrownWidget=="Скрыть"){settings.HideRest=true;settings.CrownWidget="Кот";}
            settings.Zoom=Math.Max(65,Math.Min(145,settings.Zoom));
            if(settings.PingZones==null)settings.PingZones=new Dictionary<string,PingZone>();
            if(settings.MeterVersion<2){settings.MeterVersion=2;settings.HudGame=true;}
            if(!new[]{"tiny","base","small","TinyASR"}.Contains(settings.LocalModel))settings.LocalModel="base";
            settings.HudSize=Math.Max(12,Math.Min(24,settings.HudSize));
            if((settings.HudMask&31)==0)settings.HudMask=31;
            if(testMode) settings.Zoom=100;
            data = store.Read<Workspace>("workspace.json");
            clipboard = new ClipboardHistory(store);
            shelf = new FileShelf(store);
            try { dirty = shelf.RestoreIndex(data.Shelf); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            SetAccent();

            Title = "Naro";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Width = settings.Width;
            Height = 618;
            Left = SystemParameters.PrimaryScreenWidth / 2 - Width / 2;
            Top = 0;
            UseLayoutRounding = true;

            var root = new Grid();
            shellLayer.RenderTransform=shellSlide;
            root.Children.Add(shellLayer);
            shellLayer.Children.Add(cat);
            var overlay = new Grid();
            cat.OutlineChanged += (s, e) => overlay.Clip = cat.Outline;
            shellLayer.Children.Add(overlay);
            notch = Ui.Button(L.T("show.or.collapse.naro"), ToggleFromNotch);
            notch.Width = 150;
            notch.Height = CatNotch.FaceBand;
            notch.MinHeight = 0;
            notch.Margin = new Thickness(0);
            notch.VerticalAlignment = VerticalAlignment.Top;
            notch.HorizontalAlignment = HorizontalAlignment.Center;
            notch.Template = (ControlTemplate)Application.Current.FindResource("NotchButton");
            notch.Focusable=false;
            notch.Content = null;
            AttachFileDrop();
            notch.ToolTip=L.T("open.or.collapse.naro");
            System.Windows.Automation.AutomationProperties.SetName(notch,L.T("open.or.collapse.naro"));
            notch.MouseRightButtonUp += (s,e) => {
                if(!expanded && settings.CrownWidget=="Музыка"){
                    MediaCommand(0);
                    e.Handled=true;
                }
            };

            panelContent = new DockPanel { LastChildFill = true };
            body = new Border
            {
                Child = panelContent, Visibility = Visibility.Hidden, RenderTransform = bodyOffset,
                Margin = new Thickness(22, 0, 22, 16)
            };
            KeyboardNavigation.SetTabNavigation(body,KeyboardNavigationMode.Cycle);
            overlay.Children.Add(body);
            CreateNotice();
            overlay.Children.Add(notch);
            overlay.Children.Add(noticeHost);
            var header = new DockPanel { Height=64 };
            settingsButton = Ui.IconButton("\uE713", L.T("settings"), OpenSettings);
            pin = new ToggleButton { Style = (Style)Application.Current.FindResource("PinToggle") };
            pin.Checked += (s, e) => UpdatePin();
            pin.Unchecked += (s, e) => UpdatePin();
            UpdatePin();
            var collapse = Ui.IconButton("\uE721", L.T("find.files"), ToggleFinder);
            collapse.Margin = new Thickness(0, 0, 0, 6);
            var actions = headerActions = new StackPanel{Orientation=Orientation.Horizontal,Children={pin,settingsButton,collapse,JobButton()}};
            actions.Margin=new Thickness(0,2,0,0);
            collapse.ToolTip=L.T("search.2")+Shortcut("search","");
            settingsButton.Background=collapse.Background=Brushes.Transparent;
            settingsButton.Content=Surface.Glyph("settings","Ink",18);
            collapse.Content=Surface.Glyph("search","Ink",18);
            actions.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(actions, Dock.Right);
            header.Children.Add(actions);
            var logo = Ui.Text("naro", 26, "Ink", true);
            logo.FontWeight=FontWeights.Bold;
            logo.Margin = new Thickness(0, -4, 13, 0);
            logoRow = new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Children={logo}};
            logoRow.Margin=new Thickness(0,0,0,5);
            mode = Ui.Text(L.T("ready"), 12, "Muted");
            mode.VerticalAlignment = VerticalAlignment.Center;
            modeDot.Fill = Ui.Brush("Mint");
            modeDot.VerticalAlignment = VerticalAlignment.Center;
            modeDot.Margin = new Thickness(0, 0, 5, 0);
            logoRow.Children.Add(new Border
            {
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 0, 0),
                Child = new StackPanel
                {
                    Orientation = Orientation.Horizontal, Children = { modeDot, mode }
                }
            });
            logoRow.Children.Add(VpnIndicator());
            header.Children.Add(logoRow);
            DockPanel.SetDock(header, Dock.Top);
            panelContent.Children.Add(header);
            tabs = new UniformGrid { Columns = 4, Rows = 1 };
            var navigation = new Border {
                CornerRadius=new CornerRadius(22), Background=Ui.Brush("Card"),
                BorderThickness=new Thickness(1), BorderBrush=Ui.Brush("Rim"),
                Padding=new Thickness(4), Margin=new Thickness(0,0,0,9), Child=TabLayer()
            };
            DockPanel.SetDock(navigation, Dock.Top);
            panelContent.Children.Add(navigation);

            status = Ui.Text("", 11.5, "Muted");
            status.TextTrimming = TextTrimming.CharacterEllipsis;
            status.TextWrapping = TextWrapping.NoWrap;
            statusBar = new Border
            {
                BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = Ui.Brush("Edge"),
                Child = status, Padding = new Thickness(0, 8, 0, 1), Margin = new Thickness(0, 7, 0, 0),
                Visibility = Visibility.Collapsed
            };
            DockPanel.SetDock(statusBar, Dock.Bottom);
            panelContent.Children.Add(statusBar);
            DockPanel.SetDock(guide,Dock.Top);panelContent.Children.Add(guide);
            content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            panelContent.Children.Add(content);
            CreateFinder(root);
            Content = root;
            ApplyShell();

            ApplyIcon();
            tray = new Forms.NotifyIcon { Icon = trayIcon, Text = L.T("naro.desktop.assistant"), Visible = !testMode };
            var menu = TrayRenderer.Create(AppIcon);
            menu.Items.Add(L.T("open.naro"), null, (s, e) => Expand(true));
            var quietItem = new Forms.ToolStripMenuItem(L.T("do.not.disturb")) { CheckOnClick = true };
            menu.Items.Add(quietItem);
            var historyItem = new Forms.ToolStripMenuItem(L.T("track.clipboard.history")) { CheckOnClick = true };
            menu.Items.Add(historyItem);
            menu.Opening += (s, e) => historyItem.Checked = settings.Clipboard;
            historyItem.Click += (s, e) => Safe(L.T("clipboard"), () =>
            {
                bool old = settings.Clipboard;
                settings.Clipboard = historyItem.Checked;
                try { store.Write("settings.json", settings); }
                catch { settings.Clipboard = old; throw; }
                if (!settings.Clipboard) clipDelay.Stop();
                else clipSeen=Platform.GetClipboardSequenceNumber();
                if (recents != null) Render();
            });
            menu.Opening += (s, e) => quietItem.Checked = settings.Quiet;
            quietItem.Click += (s, e) => Safe(L.T("notifications"), () =>
            {
                bool old = settings.Quiet;
                settings.Quiet = quietItem.Checked;
                try { store.Write("settings.json", settings); }
                catch { settings.Quiet = old; throw; }
                if (settings.Quiet) SilenceNotices();
                UpdateMode();
            });
            menu.Items.Add(new Forms.ToolStripSeparator());
            AddCaptureTrayItems(menu);
            menu.Items.Add(L.T("preview.title"),null,(s,e)=>ChoosePreview());
            menu.Items.Add(L.T("start.or.stop.dictation"), null, async (s, e) => await ToggleVoice());
            var meter=new Forms.ToolStripMenuItem(L.T("performance.overlay"));
            menu.Items.Add(meter);
            menu.Opening+=(s,e)=>meter.Checked=settings.HudEnabled;
            meter.Click+=(s,e)=>ToggleHud();
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(L.T("up.check"),null,async(s,e)=>await CheckUpdate(true));
            menu.Items.Add(L.T("tour.replay"),null,(s,e)=>Tour(0));
            menu.Items.Add(L.T("settings"), null, (s, e) => OpenSettings());
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(L.T("quit"), null, async (s, e) => await Quit());
            tray.ContextMenuStrip = menu;
            tray.MouseDoubleClick += (s, e) => Expand(true);
            clipDelay = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(25) };
            clipDelay.Tick += (s, e) => { clipDelay.Stop(); ReadClipboard(clipAttempts); };
            save = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
            save.Tick += (s, e) => { save.Stop(); SaveWorkspace(); };
            pulse = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(85) };
            pulse.Tick += (s, e) => Pulse();
            IsVisibleChanged+=(s,e)=>SyncClockFrames();
            Closed+=(s,e)=>CompositionTarget.Rendering-=DrawClockFrame;
            seconds = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000) };
            seconds.Tick += (s, e) => Tick();

            SourceInitialized += (s, e) =>
            {
                handle = new WindowInteropHelper(this).Handle;
                source = HwndSource.FromHwnd(handle);
                SetPanelRenderer();
                Reposition();
                if (testMode) return;
                source.AddHook(Receive);
                clipSeen=Platform.GetClipboardSequenceNumber();
                Platform.AddClipboardFormatListener(handle);
                System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged += OnNetworkChange;
                devices = Platform.WatchDevices(handle);
                IList<string> failed = RegisterKeys(settings.Hotkeys);
                if (failed.Count > 0) Tell(L.T("keyboard.shortcuts"), L.T("taken.or.unavailable") + string.Join(", ", failed), true);
            };
            Loaded += (s, e) =>
            {
                Reposition();
                if (testMode) return;
                if(!File.Exists(store.FileAt("tour-v1.done")))Dispatcher.BeginInvoke(new Action(()=>{if(!quitting && !capturing && dialogDepth==0)Tour(-1);}),DispatcherPriority.ApplicationIdle);
                if(store.Recovered)Tell(L.T("recovery"),L.T("some.data.could.not.be.read"),true);
                SyncHud();WatchDownloads();ConfigureLan();
                AutomaticUpdates();
                pulse.Start();
                seconds.Start();
                UpdateMode();
                nextBlink = DateTime.Now.AddSeconds(5);
                nextIdle = DateTime.Now.AddSeconds(2.4);
                SaveWorkspace();
                if (!quiet) suppressHover = DateTime.Now.AddMilliseconds(450);
                Tick();
            };
            Closing += async (s, e) => {
                if(quitting)return;
                e.Cancel = true;
                await Dispatcher.Yield();
                await Quit();
            };
            if(!testMode) Application.Current.SessionEnding+=(s,e)=>{SaveWorkspace();if(resume!=null)resume.Set();};
            PreviewKeyDown += (s, e) => { if(!finding && tour>=-1 && e.Key==Key.Escape){Tour(-2);e.Handled=true;return;} if(finding)FinderKey(e);else if(expanded && dialogDepth==0 && !e.Handled){
                if (workKeys != null) workKeys(e);
                if (e.Handled) return;
                if(Keyboard.Modifiers==ModifierKeys.Control && e.Key>=Key.D1 && e.Key<=Key.D4){
                    Navigate(new[]{"home","capture","work","system"}[e.Key-Key.D1],null);
                    ((Button)tabs.Children[e.Key-Key.D1]).Focus();e.Handled=true;
                }
            } };
        }

        private IntPtr Receive(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            // WM_MOUSEACTIVATE: deliver the click without taking keyboard focus from the previous app.
            if(message==0x21 && !finding && dialogDepth==0 &&
                (!expanded || notch.IsMouseOver || (voiceTrigger != null && voiceTrigger.IsMouseOver))){
                handled=true;return new IntPtr(3);
            }
            if (message == Platform.Hotkey)
            {
                string action;
                if (hotkeys.TryGetValue(wParam.ToInt32(), out action)){
                    var target=Platform.ActiveWindow();
                    Dispatcher.BeginInvoke(new Action(() => {if(!quitting)HotkeyAction(action,target);}));
                }
                handled = true;
            }
            else if (message == Platform.ClipboardUpdate && settings.Clipboard)
            {
                clipDelay.Stop();clipDelay.Interval=TimeSpan.FromMilliseconds(25);clipAttempts=0;clipDelay.Start();
            }
            else if (message == Platform.DeviceChange && settings.NotifyDevice &&
                (wParam.ToInt64() == 0x8000 || wParam.ToInt64() == 0x8004) &&
                !vpnToggling && DateTime.UtcNow>ignoreDevicesUntil && (DateTime.Now - lastDevice).TotalSeconds > 4)
            {
                lastDevice = DateTime.Now;
                DeviceNotice(wParam.ToInt64()==0x8000);
            }
            else if (message == Platform.PowerBroadcast && settings.NotifyPower)
            {
                if (wParam.ToInt64() == 7 || wParam.ToInt64() == 18)
                {
                    if ((DateTime.Now - lastPower).TotalSeconds > 5)
                        Tell("power", L.T("windows.resumed.from.sleep"), true);
                    lastPower = DateTime.Now;
                }
                else if (wParam.ToInt64() == 10)
                {
                    var current = Forms.SystemInformation.PowerStatus.PowerLineStatus;
                    if (powerLine != current)
                    {
                        powerLine = current;
                        Tell("power", current == Forms.PowerLineStatus.Online ? L.T("connected.to.ac.power") : L.T("power.source.changed"), true);
                    }
                }
            }
            else if (message == Platform.DisplayChange || message == 0x02E0)
                Dispatcher.BeginInvoke(new Action(Reposition), DispatcherPriority.Background);
            return IntPtr.Zero;
        }

        private void OnNetworkChange(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(() => { ConfigureLan(); networkChangedAt = DateTime.Now; ignoreDevicesUntil=DateTime.UtcNow.AddSeconds(4); }));
        }

        private DateTime lastPower, ignoreDevicesUntil;
        private int deviceSequence;
        private async void DeviceNotice(bool added)
        {
            int seq=++deviceSequence;
            await Task.Delay(1500);
            if(seq!=deviceSequence || quitting || !settings.NotifyDevice || vpnToggling || DateTime.UtcNow<ignoreDevicesUntil)return;
            Tell("devices",added?L.T("device.connected"):L.T("device.disconnected"),true);
        }
        private Forms.PowerLineStatus powerLine = Forms.SystemInformation.PowerStatus.PowerLineStatus;

        private IList<string> RegisterKeys(Dictionary<string, string> keys)
        {
            foreach (int id in hotkeys.Keys) Platform.UnregisterHotKey(handle, id);
            hotkeys.Clear();
            var errors = new List<string>();
            int next = 100;
            foreach (var item in keys)
            {
                uint modifiers, code;
                if (!Platform.ParseHotkey(item.Value, out modifiers, out code) ||
                    (code != 0 && !Platform.RegisterHotKey(handle, next, modifiers, code)))
                    errors.Add(item.Value);
                else if (code != 0)
                    hotkeys.Add(next++, item.Key);
            }
            return errors;
        }

        private async void HotkeyAction(string action,IntPtr target=default(IntPtr))
        {
            if(action=="previewFile" && fileViewer!=null){fileViewer.Close();return;}
            if (dialogDepth > 0) return;
            if(action=="search"){ToggleFinder();return;}
            if(finding)CloseFinder(false);
            switch (action)
            {
                case "translate":await TranslateSelection(target);break;
                case "previewFile":PreviewSelected(target);break;
                case "color":case "ruler":case "top":
                    var foreground=Platform.ActiveWindow();DesktopAction(action,foreground==handle?previousExternal:foreground);break;
                case "gameping": await ChoosePingZone(); break;
                case "panel": Expand(true); break;
                case "shot": case "shotFull": case "video": case "videoArea":
                    await CaptureCommand(action); break;
                case "voice": await ToggleVoice(); break;
                case "ocr": case "qr": await RunCapture(action, false); break;
                case "clipboard": case "shelf":
                    if(action=="clipboard"){
                        clipFilter="";
                        if(clipDelay.IsEnabled || (clipSeen!=0 && clipSeen!=Platform.GetClipboardSequenceNumber())){
                            clipDelay.Stop();ReadClipboard(0);
                        }
                    }
                    Navigate("work", action, true);
                    if (action == "clipboard" && searchEntry != null)
                    {
                        UpdateLayout();
                        searchEntry.Focus();
                        searchEntry.SelectAll();
                    }
                    break;
            }
        }

        private System.Drawing.Point lastMouse;
        private Point lastLocal;
        private DateTime pointerRefresh;
        private void Pulse()
        {
            if (quitting) return;
            ObserveWindow();
            UpdateSpectrum();
            if(!testMode && !shelfDragging && nowToCheckShell<=DateTime.UtcNow && (yieldToShell || (expanded && shelfList!=null))){
                nowToCheckShell=DateTime.UtcNow.AddMilliseconds(250);
                bool yieldNow=DateTime.UtcNow<dragGrace || Platform.ShellDialog(handle);
                if(yieldToShell!=yieldNow){yieldToShell=yieldNow;Topmost=!yieldNow;}
            }
            if (showSignal.WaitOne(0)) Expand(true);
            var now = DateTime.Now;
            if (statusBar.IsVisible && now >= statusUntil) SetStatus("");
            if (!finding && IsVisible && !overlayHidden && !capturing && dialogDepth == 0 && !overDrop)
            {
                var mouse = Forms.Cursor.Position;
                if(mouse!=lastMouse || hoverAt!=DateTime.MinValue || waitForExit || now>=pointerRefresh){
                    lastMouse=mouse;
                    lastLocal=cat.PointFromScreen(new Point(mouse.X, mouse.Y));
                    pointerRefresh=now.AddMilliseconds(450);
                }
                if(expanded || hoverAt!=DateTime.MinValue || waitForExit || cat.OverCrown(lastLocal))
                    ProcessPointer(lastLocal, now, expanded && (EditingField() || Mouse.Captured!=null));
                Point local=lastLocal;
                AdvanceNotices(now);
                AnimateCat(local, now);
            }
            if ((settings.NotifyLayout || (expanded && layoutLabel!=null)) && (now - lastLayoutCheck).TotalMilliseconds > 315)
            {
                lastLayoutCheck = now;
                long identifier;
                string current = Platform.KeyboardLayout(out identifier);
                if (current != null && identifier != layoutId)
                {
                    if (layout != null && settings.NotifyLayout) EnqueueNotice(L.T("keyboard.layout.2"), current, true);
                    layout = current;
                    layoutId = identifier;
                    if (layoutLabel != null) layoutLabel.Text = layout;
                }
            }
            if(expanded && cover!=null && isPlaying && now>=nextPaint){nextPaint=now.AddMilliseconds(200);PaintTimeline();}
            if(data.TimerDueUtc>0 && data.TimerDueUtc<=DateTime.UtcNow.Ticks)Tick();
        }

        private double Dpi()
        {
            uint dpi = handle == IntPtr.Zero ? 0 : Platform.GetDpiForWindow(handle);
            return (dpi == 0 ? 96 : dpi) / 96.0;
        }

        private void Reposition()
        {
            if (handle == IntPtr.Zero || quitting) return;
            if(hud!=null)hud.Place();
            Forms.Screen screen = Platform.GetScreen(settings.PanelScreen);
            double dpi = Dpi();
            double zoom=Math.Max(.65,Math.Min(1.45,settings.Zoom/100.0));
            ((Grid)Content).LayoutTransform=new ScaleTransform(zoom,zoom);
            Width = Math.Min(settings.Width*zoom, screen.Bounds.Width / dpi);
            Height = Math.Min(618*zoom, (screen.WorkingArea.Bottom - screen.Bounds.Top - 5) / dpi);
            cat.Configure(Math.Max(.65,Math.Min(1.75,settings.CrownSize/100.0))/zoom, settings.HideRest && !fileJobs.Any(j=>!j.Finished), settings.SmoothCrown);
            crownHitWidth=Math.Min(settings.Width,150*Math.Max(.65,Math.Min(1.75,settings.CrownSize/100.0))/zoom);
            double headerScale=Math.Max(.65,Math.Min(1,(Width/zoom/2-62)/164));
            actionWidth=(jobButton.Visibility==Visibility.Visible?158:123)*headerScale;
            headerActions.LayoutTransform=new ScaleTransform(headerScale,headerScale);
            logoRow.LayoutTransform=new ScaleTransform(headerScale,headerScale);
            ApplyShell();
            int width = (int)Math.Round(Width * dpi), height = (int)Math.Round(Height * dpi);
            Platform.SetWindowPos(handle, new IntPtr(yieldToShell?-2:-1), screen.Bounds.Left + (screen.Bounds.Width - width) / 2,
                screen.Bounds.Top, width, height, Platform.NoActivate);
        }

        private void UpdateOverlayVisibility()
        {
            if (finding || testMode || quitting || dialogDepth > 0 || capturing || expanded) return;
            bool hide = (settings.HideRecording && video != null) ||
                (settings.HideFullscreen && Platform.Fullscreen(handle, settings.PanelScreen));
            SetOverlayHidden(hide, settings.Animate && !(settings.HideRecording && video != null));
        }

        private int fadeVersion;
        private void FadeOverlay(bool hide, bool smooth)
        {
            int version=++fadeVersion;
            double start=IsVisible ? shellSlide.Y : -150;
            double end=hide ? -150 : 0;
            shellSlide.BeginAnimation(TranslateTransform.YProperty,null);
            shellSlide.Y=smooth ? start : end;
            if(!hide && !IsVisible) { Show(); Reposition(); }
            if(!smooth || start==end)
            {
                if(hide) Hide();
                return;
            }
            var fade=new DoubleAnimation(start,end,TimeSpan.FromMilliseconds(Math.Max(160,Math.Min(420,settings.MotionMs))))
                { EasingFunction=new SineEase { EasingMode=EasingMode.EaseInOut } };
            fade.Completed+=delegate {
                if(version!=fadeVersion || quitting)return;
                shellSlide.Y=end;
                shellSlide.BeginAnimation(TranslateTransform.YProperty,null);
                if(hide && overlayHidden && !expanded) Hide();
            };
            shellSlide.BeginAnimation(TranslateTransform.YProperty,fade);
        }

        private void SetOverlayHidden(bool hide, bool smooth=false)
        {
            if (hide && !overlayHidden)
            {
                overlayHidden = true;
                SilenceNotices();
                if (activeNotice != null && activeNotice.Alarm && !dismissingNotice)
                {
                    pendingNotices.Enqueue(activeNotice);
                    DismissNotice();
                }
                FadeOverlay(true,smooth);
            }
            else if (!hide && (overlayHidden || !IsVisible))
            {
                bool returning=overlayHidden;
                overlayHidden = false;
                FadeOverlay(false,smooth && returning);
                suppressHover = DateTime.Now.AddMilliseconds(700);
            }
        }

        private void Expand(bool focus)
        {
            if (capturing || quitting) return;
            if(finding)CloseFinder(false);
            leaveAt = DateTime.MinValue;
            overlayHidden = false;
            FadeOverlay(false,false);
            if (!expanded)
            {
                expanded = true;
                DrawJob();
                if((DateTime.Now-lastSystemCheck).TotalSeconds>10) lastSystemCheck=DateTime.MinValue;
                hoverAt = DateTime.MinValue;
                pointerRefresh=DateTime.MinValue;
                if(currentPage=="home" && clockHome!=null && settings.ShowWeather==(weatherLabel!=null) &&
                    settings.Telemetry==(monitors.Count!=0)){
                    RefreshLabels();
                }else if (currentPage == "work" && renderedWork == workPage && (workPage == "edit" || workPage == "notes"))
                    RefreshLabels();
                else Render();
                AnimateShell(RevealProperty, 1, settings.Animate);
                ApplyShell();
            }
            if (focus)
            {
                manualOpenUntil = DateTime.Now.AddSeconds(3);
                Activate();
                settingsButton.Focus();
            }
        }

        private void Collapse() { Collapse(settings.Animate); }

        private void Collapse(bool animate)
        {
            if (dialogDepth > 0) return;
            if (!expanded)
            {
                if (!animate) AnimateShell(RevealProperty, 0, false);
                return;
            }
            SaveWorkspace();
            if (IsKeyboardFocusWithin) Keyboard.ClearFocus();
            expanded = false;
            audioRevision++;ReleaseEndpoint();
            StopSpectrum();
            SyncClockFrames();
            DrawJob();
            waitForExit = cat.OverCrown(Mouse.GetPosition(cat));
            manualOpenUntil = DateTime.MinValue;
            hoverAt = leaveAt = DateTime.MinValue;
            suppressHover = DateTime.Now.AddMilliseconds(600);
            body.IsHitTestVisible = false;
            cat.LookAhead();
            AnimateShell(RevealProperty, 0, animate && settings.Animate);
        }

        private void Navigate(string page, string sub, bool focus = false)
        {
            if (capturing || quitting) return;
            int previous = selectedTab;
            bool subChanged = sub != null && ((page == "work" && sub != workPage) || (page == "system" && sub != systemPage));
            currentPage = page;
            if (page == "work" && sub != null) workPage = sub;
            if (page == "system" && sub != null) systemPage = sub;
            if (expanded)
            {
                Render();
                if (previous != selectedTab || subChanged)
                    AnimateArrival((UIElement)content.Content, Math.Sign(selectedTab - previous) * 13, previous == selectedTab ? 7 : 0);
                if (focus) Expand(true);
            }
            else Expand(focus);
        }

        private readonly TranslateTransform tabOffset=new TranslateTransform();
        private int selectedTab=-1;
        private Grid TabLayer(){
            var indicator=new Border{CornerRadius=new CornerRadius(17),IsHitTestVisible=false,
                HorizontalAlignment=HorizontalAlignment.Left, RenderTransform=tabOffset};
            indicator.SetResourceReference(Border.BackgroundProperty,"Accent");
            tabs.SizeChanged+=(s,e)=>{indicator.Width=tabs.ActualWidth/4; MoveTab(false);};
            return new Grid{Children={indicator,tabs}};
        }
        private void MoveTab(bool animate){
            int index=currentPage=="capture"?1:currentPage=="work"?2:currentPage=="system"?3:0;
            double end=tabs.ActualWidth*index/4, start=tabOffset.X;
            bool glide=animate && expanded && settings.Animate && selectedTab>=0 && selectedTab!=index;
            selectedTab=index;
            tabOffset.BeginAnimation(TranslateTransform.XProperty,null);
            tabOffset.X=end;
            if(glide)tabOffset.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(start,end,TransitionTime()){
                FillBehavior=FillBehavior.Stop,EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
        }

        private void SetPanelRenderer()
        {
            if(source==null || source.CompositionTarget==null)return;
            source.CompositionTarget.RenderMode=settings.SoftwarePanel?
                System.Windows.Interop.RenderMode.SoftwareOnly:System.Windows.Interop.RenderMode.Default;
        }

        private void SetAccent()
        {
            manualAccent = Color.FromRgb(186,170,255);
            if (settings.Accent != null && System.Text.RegularExpressions.Regex.IsMatch(settings.Accent, "^#[0-9a-fA-F]{6}$"))
                manualAccent = (Color)ColorConverter.ConvertFromString(settings.Accent);
            SyncArtworkTheme();
        }

        internal static Color VisibleAccent(Color color){
            // Small labels need a contrast floor. Keep the actual user accent untouched.
            color.A=255;
            double y=.2126*color.R+.7152*color.G+.0722*color.B;
            if(y>=148)return color;
            double lift=(148-y)/(255-y);
            return Color.FromRgb((byte)(color.R+(255-color.R)*lift),(byte)(color.G+(255-color.G)*lift),(byte)(color.B+(255-color.B)*lift));
        }

        private int clipAttempts;
        private uint clipSeen;
        private void ReadClipboard(int attempts)
        {
            if (!settings.Clipboard || quitting || copyingSelection ||
                (selectionRestore!=0 && selectionRestore==Platform.GetClipboardSequenceNumber())) return;
            try
            {
                uint sequence=Platform.GetClipboardSequenceNumber();
                if(sequence!=0 && sequence==clipSeen)return;
                if (clipboard.Record(settings))
                {
                    lastClip = clipboard.Entries.FirstOrDefault();
                    if (recents != null)
                    {
                        RefreshClips(lastClip);
                    }
                    clipSeen=sequence;
                    return;
                }
            }
            catch (ExternalException) { }
            catch (Exception e) { SetStatus(L.T("clipboard.2") + e.Message);return; }
            if(attempts<5 && !clipDelay.IsEnabled){clipAttempts=attempts+1;clipDelay.Interval=TimeSpan.FromMilliseconds(35*(attempts+1));clipDelay.Start();}
        }

        private IEnumerable<Clip> ClipboardOrder()
        {
            return clipboard.Entries.OrderByDescending(item => item.Pinned);
        }

        private void Changed()
        {
            dirty = true;
            save.Stop(); save.Interval=TimeSpan.FromMilliseconds(450); save.Start();
        }

        private void SaveWorkspace()
        {
            if (!dirty) return;
            try { store.Write("workspace.json", data); dirty = false; }
            catch (Exception e)
            {
                if(!testMode && !quitting && !save.IsEnabled){
                    save.Interval=TimeSpan.FromSeconds(8);save.Start();
                }
                if ((DateTime.Now - lastSettingsError).TotalSeconds > 4)
                {
                    lastSettingsError = DateTime.Now;
                    SetStatus(L.T("save.failed") + e.Message);
                }
            }
        }

        private void SetStatus(string value)
        {
            status.Text = value;
            statusUntil = DateTime.Now.AddSeconds(6);
            status.ToolTip = value;
            statusBar.Visibility = string.IsNullOrWhiteSpace(value) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void Tell(string title, string message, bool popup, string filePath=null, bool areaShot=false)
        {
            if (!popup || (expanded && settings.Quiet && !NoticeIsAlarm(L.LegacyKey(title)))) SetStatus(message);
            data.Activity.Insert(0, new Activity { Text = L.Label(title) + " · " + message, At = DateTime.UtcNow });
            if (data.Activity.Count > 80) data.Activity.RemoveAt(data.Activity.Count - 1);
            Changed();
            if (activityList != null) activityList.ItemsSource = data.Activity.ToArray();
            if (popup) EnqueueNotice(title, message,false,filePath,areaShot);
        }

        private async Task Quit()
        {
            if (quitting) return;
            if(dialogDepth>0 || capturing || shotBusy || pinningShot){SetStatus(L.T("finish.the.current.action.before.quitting"));return;}
            SaveWorkspace();
            if(dirty && !Confirm(L.T("could.not.save.your.data.quit")))return;
            if(finding)CloseFinder(false);
            quitting = true;
            foreach(var target in attached.Keys.ToArray())UnpinWindow(target);
            StopSpectrum();
            StopLan();
            await StopFileJobs();
            SyncHud();if(resume!=null)resume.Set();
            WatchDownloads();
            pulse.Stop(); seconds.Stop(); clipDelay.Stop(); save.Stop();
            if (video != null)
            {
                video.Stop();
                try { await video.Completion; } catch { }
            }
            if (voice != null)
            {
                voice.Stop();
                try { await voice.Completion; } catch { }
            }
            while (shelfBusy || samplingHardware) await Task.Delay(150);
            SaveWorkspace();

            foreach (int id in hotkeys.Keys) Platform.UnregisterHotKey(handle, id);
            System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged -= OnNetworkChange;
            Platform.RemoveClipboardFormatListener(handle);
            if (devices != IntPtr.Zero) Platform.UnregisterDeviceNotification(devices);
            if (source != null) source.RemoveHook(Receive);
            tray.Visible = false;
            tray.ContextMenuStrip.Dispose();
            tray.Dispose();
            trayIcon.Dispose();
            ReleaseEndpoint();
            hardware.Dispose();
            network.Dispose();
            Close();
            Application.Current.Shutdown();
        }
    }
}
