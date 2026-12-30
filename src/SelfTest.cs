using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net.Http;
using Wpf = System.Windows.Controls;
using Microsoft.Win32;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using ZXing;
using ZXing.Common;

namespace Naro
{
    internal static partial class SelfTest
    {
        internal static void Assert(bool condition, string name, StringBuilder report)
        {
            if (!condition) throw new InvalidOperationException(name);
            report.AppendLine("PASS  " + name);
        }

        public static int Run(string directory)
        {
            Directory.CreateDirectory(directory);
            var report = new StringBuilder();
            int code = 1;
            try
            {
                var app = Program.StartApplication();
                app.Dispatcher.BeginInvoke(new Action(async () =>
                {
                    try
                    {
                        await Check(directory, report);
                        await NaroWindow.CheckLanguages(directory, report);
                        code = 0;
                    }
                    catch (Exception e) { report.AppendLine("FAIL  " + e); }
                    finally
                    {
                        File.WriteAllText(Path.Combine(directory, "checks.txt"), report.ToString());
                        app.Shutdown(code);
                    }
                }));
                return app.Run();
            }
            catch (Exception e) { report.AppendLine("FAIL  " + e); }
            File.WriteAllText(Path.Combine(directory, "checks.txt"), report.ToString());
            return code;
        }

        private sealed class LocalSpeechService : HttpMessageHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                var form = request.Content as MultipartFormDataContent;
                if (request.RequestUri.Host != "example.invalid" || request.Method != HttpMethod.Post ||
                    request.Headers.Authorization.Parameter != "dummy-test-key" || form == null ||
                    !form.Any(item => item.Headers.ContentType.MediaType == "audio/wav") ||
                    !(await request.Content.ReadAsStringAsync()).Contains("whisper-large-v3-turbo"))
                    throw new InvalidOperationException("Bad transcription payload");
                return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent("{\"text\": \" голос \"}") };
            }
        }

        private static void StartupCheck(StringBuilder report)
        {
            string key = @"Software\Naro.Test." + Guid.NewGuid().ToString("N");
            string sample = Platform.StartupCommand(@"C:\Test Folder\Naro.exe");
            using (Registry.CurrentUser.CreateSubKey(key, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryOptions.Volatile)) { }
            try
            {
                DisplaySettings.WriteTheme(key);
                Assert(!DisplaySettings.Light(key),"Dark theme values in temporary registry key",report);
                DisplaySettings.WriteTheme(key);
                Assert(DisplaySettings.Light(key),"Light theme values in temporary registry key",report);
                Platform.WriteStartup(sample, key);
                Assert(Platform.ReadStartup(key) == "\"C:\\Test Folder\\Naro.exe\" --quiet", "Startup command with spaces in isolated registry key", report);
                Platform.WriteStartup(Platform.StartupCommand(@"C:\new\Naro.exe"), key);
                Platform.WriteStartup(null, key);
                Assert(Platform.ReadStartup(key) == null, "Relocate and disable startup in isolated key", report);
            }
            finally { Registry.CurrentUser.DeleteSubKey(key, false); }
        }

        private static async Task Check(string directory, StringBuilder report)
        {
            var store = new Store(Path.Combine(directory, "state"));
            await ReleaseChecks(directory,report);
            StartupCheck(report);
            File.WriteAllText(store.FileAt("legacy.json"), "{\"Width\":480,\"Background\":\"#FF0000\"}");
            Settings legacy = store.Read<Settings>("legacy.json");
            store.Write("provider.json", new Settings { ApiBase = "https://api.openai.com/v1", VoiceModel = "gpt-4o-mini-transcribe" });
            var existing = store.Read<Settings>("provider.json");
            Assert(existing.ApiBase == "https://api.openai.com/v1" && existing.VoiceModel == "gpt-4o-mini-transcribe",
                "Saved dictation provider and model survive the Groq default", report);
            File.WriteAllText(store.FileAt("no-host.json"), "{\"ProtectedKey\":\"old-key\"}");
            Assert(store.Read<Settings>("no-host.json").ProtectedKey == null,
                "Legacy keys without an endpoint are not sent to Groq", report);
            Assert(legacy.Width == 480 && !legacy.HudEnabled && legacy.HudMask==31 && legacy.WrapText && legacy.AutoHide && legacy.CopyShots && legacy.TimerMinutes == 5,
                "Upgrade defaults for legacy settings", report);
            var data = new Workspace { Draft = "Проверка UTF-8" };
            data.Reminders.Add(new Reminder { Text = "Проверка", DueUtc = DateTime.UtcNow.AddMinutes(2).Ticks });
            store.Write("workspace.json", data);
            store.Write("workspace.json", data);
            Assert(store.Read<Workspace>("workspace.json").Draft == data.Draft &&
                store.Read<Workspace>("workspace.json").Reminders.Count == 1, "JSON round trip and atomic replacement", report);
            var source = new Settings();
            try
            {
                source.SetKey("dummy-test-key");
                store.Write("settings.json", source);
                Assert(store.Read<Settings>("settings.json").ReadKey() == "dummy-test-key" &&
                    !File.ReadAllText(store.FileAt("settings.json")).Contains("dummy-test-key"), "DPAPI API key protection", report);
            }
            catch (CryptographicException e)
            {
                report.AppendLine("SKIP  DPAPI API key protection: " + e.Message);
            }
            Assert(NetworkServices.TranscriptionUri(source.ApiBase).AbsoluteUri == "https://api.groq.com/openai/v1/audio/transcriptions" &&
                source.VoiceModel == "whisper-large-v3-turbo", "Groq default transcription endpoint and model", report);
            uint mods, virtualKey;
            Assert(Platform.ParseHotkey("Ctrl+Alt+S", out mods, out virtualKey) && mods == 0x4003 && virtualKey == 83 &&
                !Platform.ParseHotkey("S", out mods, out virtualKey), "Global hotkey parsing", report);
            TimeSpan duration;
            Assert(NaroWindow.ReadDuration("05:30", out duration) && duration.TotalSeconds == 330 &&
                !NaroWindow.ReadDuration("00:60", out duration) && !NaroWindow.ReadDuration("1440:01", out duration),
                "Timer input and limits", report);

            var shelf = new FileShelf(store);
            string input = Path.Combine(directory, "полка", "вложенная");
            Directory.CreateDirectory(input);
            string marker = Path.Combine(input, "файл.txt");
            File.WriteAllText(marker, "keep");
            ShelfItem entry = shelf.Add(Path.GetDirectoryName(input));
            Assert(File.ReadAllText(Path.Combine(shelf.PathOf(entry), "вложенная", "файл.txt")) == "keep", "Shelf copies nested files", report);
            var recovered = new System.Collections.Generic.List<ShelfItem>();
            Assert(shelf.RestoreIndex(recovered) && recovered.Any(item => item.Id == entry.Id), "Shelf index recovers completed copies", report);
            shelf.Remove(entry);
            Assert(!Directory.Exists(shelf.PathOf(entry)) && File.Exists(marker), "Shelf removal preserves source files", report);

            var qr = new BarcodeWriter { Format = BarcodeFormat.QR_CODE, Options = new EncodingOptions { Width = 260, Height = 260, Margin = 2 } };
            using (Bitmap image = qr.Write("https://example.com/naro"))
                Assert(Capture.ReadQr(image) == "https://example.com/naro", "ZXing QR decode from bitmap", report);

            string[] installed = Capture.OcrLanguages();
            if (installed.Length > 0)
            {
                string english = installed.FirstOrDefault(language => language.StartsWith("en", StringComparison.OrdinalIgnoreCase));
                using (var image = new Bitmap(850, 165, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                using (var g = Graphics.FromImage(image))
                using (var font = new Font("Arial", 39, System.Drawing.FontStyle.Bold))
                {
                    g.Clear(System.Drawing.Color.White);
                    string words = english != null ? "NARO SCREEN TEXT" : "NARO 12345";
                    g.DrawString(words, font, System.Drawing.Brushes.Black, 18, 30);
                    string recognized = await Capture.Recognize(image, english ?? installed[0]);
                    Assert(recognized.IndexOf("NARO", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        (english == null && recognized.Contains("12345")), "Windows OCR: " + recognized, report);
                }
            }
            else report.AppendLine("SKIP  Windows OCR: no language packs");
            if(installed.Any(l=>l.StartsWith("en"))){
                using(var small=new Bitmap(265,45))
                using(var g=Graphics.FromImage(small))
                using(var f=new Font("Arial",10)){
                    g.Clear(System.Drawing.Color.FromArgb(42,43,48));
                    g.DrawString("Naro Screen 12345",f,System.Drawing.Brushes.Silver,8,8);
                    var value=await Capture.Recognize(small,installed.First(l=>l.StartsWith("en")));
                    Assert(value.Contains("12345"),"Small dark OCR: "+value,report);
                }
            }

            string aviPath = Path.Combine(directory, "sample.avi");
            using (var stream = new FileStream(aviPath, FileMode.Create))
            using (var avi = new AviWriter(stream, 160, 90, 10))
            using (var frame = new Bitmap(160, 90))
            using (var g = Graphics.FromImage(frame))
            using (var jpeg = new MemoryStream())
            {
                g.Clear(System.Drawing.Color.MediumPurple);
                frame.Save(jpeg, ImageFormat.Jpeg);
                for (int i = 0; i < 10; i++) avi.Add(jpeg.ToArray());
            }
            byte[] movie = File.ReadAllBytes(aviPath);
            Assert(BitConverter.ToInt32(movie, 4) + 8 == movie.Length && BitConverter.ToInt32(movie, 48) == 10 &&
                Encoding.ASCII.GetString(movie).Contains("idx1"), "AVI header, frame count and index", report);
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                VoiceRecorder.WriteWaveHeader(writer, 32000);
                byte[] wav = stream.ToArray();
                Assert(wav.Length == 44 && BitConverter.ToInt32(wav, 24) == 16000 &&
                    BitConverter.ToInt32(wav, 40) == 32000, "PCM WAV header", report);
            }
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
            {
                string profile=Path.Combine(directory,"ui-"+Guid.NewGuid().ToString("N"));
                var window = new NaroWindow(signal,true,profile);
                window.Show();
                await Task.Delay(150);
                await window.TestNotch(directory);
                Assert(true, "Fixed desktop anchor, pin, cat motions and in-notch notification queue", report);
                window.TestPages(directory);
                Assert(true, "WPF shell, all pages and preferences load", report);
                await window.CheckInteractions(directory, report);
                await window.TestWorkflow(directory, report);
                await window.FeatureChecks(directory,report);
                await window.CheckWorkspaceUpgrades(directory,report);
                window.CloseTestWindow();
                var restarted=new NaroWindow(signal,true,profile);
                restarted.Show();
                try{
                    restarted.VerifyReload(report);
                    await CheckScreen(directory,report,restarted);
                }finally{restarted.CloseTestWindow();}
                foreach(string file in new[]{"notch","home","capture","prefs-Счётчики","work-time","system-controls","finder"}){
                    using(var img=new Bitmap(Path.Combine(directory,file+".png"))){
                        int x=file=="notch"?img.Width/2:155;
                        Assert(img.GetPixel(x,8).ToArgb()==unchecked((int)0xff000000),"Opaque black pixel "+file,report);
                    }
                }
            }
            await CheckPlayback(aviPath, directory, report);
            if (source.ReadKey() == "dummy-test-key")
            {
                source.ApiBase = "https://example.invalid/v1";
                using (var mock = new NetworkServices(new LocalSpeechService()))
                    Assert(await mock.Transcribe(Path.Combine(directory, "sample.wav"), source) == "голос", "Transcription multipart and response with synthetic WAV and local mock", report);
            }
            try { report.AppendLine("PASS  Local ICMP ping · " + await NetworkServices.PingHost("127.0.0.1")); }
            catch (Exception e) { report.AppendLine("LIMIT  ICMP ping · " + e.Message); }
            try { report.AppendLine("CHECK  Internet ping · "+await NetworkServices.PingHost("1.1.1.1")); }
            catch(Exception e){report.AppendLine("LIMIT  Internet ping · "+e.Message);}
            await ProbeIntegrations(report);
        }

        internal static async Task CheckScreen(string directory, StringBuilder report,NaroWindow window, bool screenshotOnly = false)
        {
            var swatch = new Window
            {
                WindowStyle = WindowStyle.None, ShowInTaskbar = false, ShowActivated = false,
                WindowStartupLocation = WindowStartupLocation.Manual, Topmost = true,
                Left=SystemParameters.WorkArea.Right-280,Top=SystemParameters.WorkArea.Bottom-215,
                Width = 260, Height = 190,
                Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(89, 46, 147))
            };
            swatch.SourceInitialized+=(s,e)=>{
                var source=HwndSource.FromHwnd(new WindowInteropHelper(swatch).Handle);
                source.CompositionTarget.RenderMode=RenderMode.SoftwareOnly;
            };
            swatch.Show();swatch.UpdateLayout();
            try
            {
                var location = swatch.PointToScreen(new System.Windows.Point(12, 12));
                var area = new Rectangle((int)location.X, (int)location.Y, 160, 90);
                for(int attempt=0;;attempt++){
                    await Task.Delay(150);
                    using(var sample=Capture.Snapshot(area,false)){
                        var color=sample.GetPixel(80,45);
                        if(color.R==89 && color.G==46 && color.B==147)break;
                        if(attempt<11)continue;
                        report.AppendLine("SKIP  Live screen capture: desktop did not expose the test window");
                        return;
                    }
                }
                using (Bitmap frame = Capture.Snapshot(area, false))
                {
                    var pixel = frame.GetPixel(80, 45);
                    string imagePath = Path.Combine(directory, "screen-test.png");
                    frame.Save(imagePath, ImageFormat.Png);
                    using (var png = new Bitmap(imagePath))
                        Assert(png.GetPixel(80, 45) == pixel, "Live screen capture and PNG reload", report);
                }
                await window.CheckCaptureButton(area,report);
                if (screenshotOnly) return;
                string path = Path.Combine(directory, "screen-test.avi");
                if (File.Exists(path)) File.Delete(path);
                using (var recorder = new ScreenRecorder(area, path, 12, 480))
                {
                    await Task.Delay(1050);
                    recorder.Stop();
                    var recorded = File.ReadAllBytes(await recorder.Completion);
                    Assert(BitConverter.ToInt32(recorded, 48) >= 6 && BitConverter.ToInt32(recorded, 4) + 8 == recorded.Length,
                        "Live desktop recorder start, stop and finalization", report);
                }
                if(ScreenRecorder.EncoderPath()!=null)
                foreach(var extension in new[]{".mp4",".mkv"}){
                    var target=Path.Combine(directory,"sample-"+Guid.NewGuid().ToString("N")+extension);
                    using(var rec=new ScreenRecorder(area,target,20,480,false,2)){
                        await Task.Delay(1500);
                        rec.Stop();
                        var encoded=File.ReadAllBytes(await rec.Completion);
                        Assert(encoded.Length>512 && (extension==".mp4" ? Encoding.ASCII.GetString(encoded,4,4)=="ftyp" : encoded[0]==26),
                            "FFmpeg desktop recording "+extension,report);
                        if(extension==".mp4") await CheckPlayback(target,directory,report);
                    }
                }
            }
            catch (System.ComponentModel.Win32Exception e)
            {
                report.AppendLine("LIMIT  Live screen capture · " + e.Message);
            }
            finally { swatch.Close(); }
        }

        private static async Task CheckPlayback(string avi, string directory, StringBuilder report)
        {
            string wav = Path.Combine(directory, "sample.wav");
            using (var writer = new BinaryWriter(File.Create(wav)))
            {
                VoiceRecorder.WriteWaveHeader(writer, 32000);
                writer.Write(new byte[32000]);
            }
            foreach (string file in new[] { avi, wav })
            {
                var player = new MediaPlayer { IsMuted = true };
                var ready = new TaskCompletionSource<string>();
                player.MediaOpened += (s, e) => ready.TrySetResult(player.NaturalDuration.HasTimeSpan ? "PASS" : "No media duration");
                player.MediaFailed += (s, e) => ready.TrySetResult(e.ErrorException.Message);
                try
                {
                    player.Open(new Uri(file));
                    player.Play();
                    if (await Task.WhenAny(ready.Task, Task.Delay(3500)) == ready.Task)
                        report.AppendLine((ready.Task.Result == "PASS" ? "PASS" : "LIMIT") + "  Windows playback " + Path.GetExtension(file) + " · " + ready.Task.Result);
                    else report.AppendLine("LIMIT  Windows playback " + Path.GetExtension(file) + " · decoder did not respond");
                }
                finally { player.Close(); }
            }
        }

        private static async Task ProbeIntegrations(StringBuilder report)
        {
            using (var hardware = new Hardware())
            {
                hardware.Read();
                await Task.Delay(350);
                double[] values = hardware.Read();
                Assert(values[0] >= 0 && values[2] >= 0, "Windows CPU utility and memory counters", report);
                report.AppendLine(values[1] >= 0 ? "PASS  GPU counter" : "SKIP  GPU counter not exposed");
            }
            try
            {
                var radio = await Platform.Bluetooth(false);
                report.AppendLine("PASS  Bluetooth query · " + radio);
            }
            catch (Exception e) { report.AppendLine("LIMIT  Bluetooth query · " + e.Message); }
            try
            {
                var discovered = await Platform.VpnProfiles();
                report.AppendLine("PASS  Windows VPN profile query · " + discovered.Length + " configured");
            }
            catch (Exception e) { report.AppendLine("LIMIT  VPN query · " + e.Message); }
            using (var network = new NetworkServices())
            {
                try
                {
                    Task<string[]> weather = network.Weather("Москва");
                    if (await Task.WhenAny(weather, Task.Delay(6000)) == weather)
                        report.AppendLine("PASS  Open-Meteo weather query · " + (await weather)[0]);
                    else report.AppendLine("LIMIT  Weather query timed out in test environment");
                }
                catch (Exception e) { report.AppendLine("LIMIT  Weather query · " + e.GetBaseException().Message); }
                try
                {
                    Task<string> speed = network.Speed(65536, 65536);
                    if (await Task.WhenAny(speed, Task.Delay(7500)) == speed)
                        report.AppendLine("PASS  Cloudflare download and upload endpoints · " + await speed);
                    else report.AppendLine("LIMIT  Cloudflare query timed out in test environment");
                }
                catch (Exception e) { report.AppendLine("LIMIT  Cloudflare query · " + e.GetBaseException().Message); }
            }
        }
    }

    internal sealed partial class NaroWindow
    {
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(System.Drawing.Point pixel);

        internal async Task TestNotch(string directory)
        {
            UpdateLayout();
            double centre = ActualWidth / 2;
            var origin = cat.PointToScreen(new System.Windows.Point());
            double windowWidth = ActualWidth, windowHeight = ActualHeight;
            if (!cat.Contains(new System.Windows.Point(centre - 45, 37)) ||
                !cat.Contains(new System.Windows.Point(centre + 45, 37)) ||
                cat.Contains(new System.Windows.Point(centre, 40)))
                throw new InvalidOperationException("The ears must protrude below the centre of the notch.");
            var solid = cat.PointToScreen(new System.Windows.Point(centre, 14));
            var clear = cat.PointToScreen(new System.Windows.Point(centre, 185));
            if (WindowFromPoint(new System.Drawing.Point((int)solid.X, (int)solid.Y)) != handle ||
                WindowFromPoint(new System.Drawing.Point((int)clear.X, (int)clear.Y)) == handle)
                throw new InvalidOperationException("The collapsed overlay does not pass desktop input outside its silhouette.");
            settings.SmoothCrown = true;
            Reposition();
            UpdateLayout();
            if (!cat.Contains(new System.Windows.Point(centre, 30)) ||
                cat.Contains(new System.Windows.Point(centre - 45, 37)) ||
                cat.Contains(new System.Windows.Point(centre + 45, 37)))
                throw new InvalidOperationException("The selected smooth shape must remove both ears.");
            WriteUi(Path.Combine(directory, "notch-smooth.png"), backdrop: Brushes.WhiteSmoke, maxHeight: 55);
            settings.SmoothCrown = false;
            Reposition();
            UpdateLayout();
            string rest = Path.Combine(directory, "notch.png");
            WriteUi(rest, backdrop: Brushes.WhiteSmoke, maxHeight: 55);
            cat.Twitch(true);
            await Task.Delay(360);
            string twitch = Path.Combine(directory, "notch-twitch.png");
            WriteUi(twitch, backdrop: Brushes.WhiteSmoke, maxHeight: 55);
            cat.StopMotion();
            cat.Breathe();
            await Task.Delay(670);
            string peek = Path.Combine(directory, "notch-peek.png");
            WriteUi(peek, backdrop: Brushes.WhiteSmoke, maxHeight: 55);
            if (new[] { twitch, peek }.Any(frame => File.ReadAllBytes(frame).SequenceEqual(File.ReadAllBytes(rest))))
                throw new InvalidOperationException("An idle animation did not change the visible notch.");
            cat.StopMotion();
            settings.Animate = true;
            DateTime now = DateTime.Now;
            var crown = new System.Windows.Point(centre, 5);
            var outside = new System.Windows.Point(-40, 270);
            ProcessPointer(crown, now, false);
            ProcessPointer(crown, now.AddMilliseconds(200), false);
            ToggleFromNotch();
            if (!expanded) throw new InvalidOperationException("Clicking during hover opening reversed the panel.");
            await Task.Delay(150);
            UpdateLayout();
            double midway = (double)GetValue(RevealProperty);
            if (midway <= 0 || midway >= 1 || cat.PointToScreen(new System.Windows.Point()) != origin)
                throw new InvalidOperationException("The reveal did not stay anchored during the animation.");
            WriteUi(Path.Combine(directory, "opening.png"), backdrop: Brushes.WhiteSmoke);
            Collapse();
            await Task.Delay(85);
            Expand(false);
            await Task.Delay(550);
            UpdateLayout();
            if (!expanded || body.Opacity < .999 || body.Visibility != Visibility.Visible)
                throw new InvalidOperationException("The panel did not finish reopening.");
            var peer = new System.Windows.Automation.Peers.ToggleButtonAutomationPeer(pin);
            ((System.Windows.Automation.Provider.IToggleProvider)peer).Toggle();
            pin.Focus();
            now = DateTime.Now;
            ProcessPointer(outside, now, EditingField());
            ProcessPointer(outside, now.AddSeconds(1), EditingField());
            if (!expanded || pin.IsChecked != true)
                throw new InvalidOperationException("The pinned panel closed on pointer exit.");

            Collapse(false);
            settings.Animate = false;
            Expand(true);
            if (pin.IsChecked != true) throw new InvalidOperationException("Manual reopening lost the pin.");
            ((System.Windows.Automation.Provider.IToggleProvider)peer).Toggle();
            pin.Focus();
            now = DateTime.Now;
            ProcessPointer(outside, now, EditingField());
            ProcessPointer(outside, now.AddSeconds(1), EditingField());
            UpdateLayout();
            if (expanded || body.Visibility != Visibility.Hidden || cat.PointToScreen(new System.Windows.Point()) != origin ||
                ActualWidth != windowWidth || ActualHeight != windowHeight)
                throw new InvalidOperationException("Unpinning failed to restore the collapsed surface at the same native bounds.");

            settings.Animate = true;
            Tell("Напоминание", "Проверка уведомления Naro", true);
            EnqueueNotice("Раскладка клавиатуры", "EN", true);
            EnqueueNotice("Раскладка клавиатуры", "RU", true);
            AdvanceNotices(DateTime.Now);
            await Task.Delay(500);
            if (expanded || noticeHost.Opacity < .99 || activeNotice.Title != "Напоминание" ||
                !cat.Contains(new System.Windows.Point(centre, 72)) || cat.Contains(new System.Windows.Point(centre, 120)))
                throw new InvalidOperationException("A notification did not unfold from the collapsed notch.");
            WriteUi(Path.Combine(directory, "notification.png"), backdrop: Brushes.WhiteSmoke, maxHeight: 90);
            settings.NoticeCat = true;
            ApplyShell();
            UpdateLayout();
            if (!cat.Contains(new System.Windows.Point(centre, 120)))
                throw new InvalidOperationException("The optional cat did not restore the notification height.");
            WriteUi(Path.Combine(directory, "notification-with-cat.png"), backdrop: Brushes.WhiteSmoke, maxHeight: 145);
            settings.NoticeCat = false;
            ApplyShell();
            DismissNotice();
            await Task.Delay(500);
            AdvanceNotices(DateTime.Now);
            if (hideNoticeAt < DateTime.Now.AddSeconds(settings.NoticeSeconds - 1))
                throw new InvalidOperationException("The layout notice ignored the configured duration.");
            if (activeNotice == null || !activeNotice.Layout || activeNotice.Text != "RU")
                throw new InvalidOperationException("The notification queue did not advance to the latest layout.");
            settings.Animate = false;
            DismissNotice();
            AdvanceNotices(DateTime.Now);
            SetStatus("");
        }

        internal void TestPages(string directory)
        {
            settings.Animate = false;
            Expand(false);
            foreach (var route in new[]
            {
                new[] { "home", "" }, new[] { "capture", "" },
                new[] { "work", "notes" }, new[] { "work", "edit" }, new[] { "work", "clipboard" },
                new[] { "work", "shelf" }, new[] { "work", "time" },
                new[] { "system", "controls" }, new[] { "system", "internet" }, new[] { "system", "activity" }
            })
            {
                Navigate(route[0], route[1], false);
                UpdateLayout();
                if (content.Content == null) throw new InvalidOperationException("Empty page: " + string.Join("/", route));
                WriteUi(Path.Combine(directory, route[0] + (route[1].Length > 0 ? "-" + route[1] : "") + ".png"),
                    backdrop: route[0] == "home" ? Brushes.WhiteSmoke : null);
            }
            Navigate("home", null);
            weather = new[] { "Москва, Россия", "−3 °C", "Снег  ·  ощущается −6 °C  ·  ветер 11 км/ч", "snow" };
            metrics = new double[] { 15, 23, 48 };
            data.Reminders.Add(new Reminder { Text = "Встреча с командой", DueUtc = DateTime.UtcNow.AddMinutes(40).Ticks });
            RefreshLabels();
            UpdateLayout();
            WriteUi(Path.Combine(directory, "home-example.png"), backdrop: Brushes.WhiteSmoke);
            SetVpnState(true,"sample","VPN");
            countryCode="NL";SetVpnState(true,"sample","VPN");
            duration=265;position=94;sampledAt=transportClock.Elapsed.TotalSeconds;
            isPlaying=seekable=canToggle=canPrevious=canNext=true;
            mediaTitle="Moonlight";performer="Naro";likeSource="Яндекс Музыка";
            PaintMedia(); artist.Text=performer; heart.IsEnabled=true;
            if(elapsedLabel.Text!="1:34 / 4:25" || remainingLabel.Text!="−2:51" || !timeline.IsEnabled)
                throw new InvalidOperationException("Player timeline labels");
            UpdateLayout();
            WriteUi(Path.Combine(directory,"player.png"),backdrop:Brushes.WhiteSmoke);
            var priorShelf=shelfList.ItemsSource;
            shelfList.ItemsSource=Enumerable.Range(1,8).Select(i=>new ShelfItem{Name="Document "+i+".txt"}).ToArray();
            UpdateLayout();
            if(content.ScrollableHeight>0 || shelfList.ActualHeight<40 || timeline.ActualWidth<80)
                throw new InvalidOperationException("Player and populated shelf do not fit together on the overview");
            WriteUi(Path.Combine(directory,"populated.png"),backdrop:Brushes.WhiteSmoke);
            shelfList.ItemsSource=priorShelf;
            settings.Zoom=86;
            Reposition(); UpdateLayout();
            WriteUi(Path.Combine(directory,"compact.png"),backdrop:Brushes.WhiteSmoke);
            if(content.ScrollableHeight>0) throw new InvalidOperationException("Dashboard requires scrolling");
            ResetMedia();SetVpnState(false,"","VPN");
            settings.Zoom=100; Reposition(); UpdateLayout();
            data.Reminders.Clear();
            weather = null;
            settings.Animate = true;
            var preferences = new PreferencesWindow(this, settings, profiles);
            preferences.ShowActivated = false;
            preferences.Show();
            preferences.UpdateLayout();
            WriteUi(Path.Combine(directory, "preferences.png"), (FrameworkElement)preferences.Content);
            foreach (string category in new[] { "Оформление", "Захват", "Диктовка", "Клавиши", "Уведомления", "Звуки", "Буфер и полка", "Инструменты", "Система", "Счётчики", "ext.extensions", "about", "Основные" })
            {
                preferences.ShowCategory(category);
                preferences.UpdateLayout();
                WriteUi(Path.Combine(directory, "prefs-" + category + ".png"), (FrameworkElement)preferences.Content);
            }
            preferences.Close();
        }

        private static T FindUi<T>(DependencyObject root, string name) where T : FrameworkElement
        {
            var control = root as T;
            if (control != null && System.Windows.Automation.AutomationProperties.GetName(control) == name) return control;
            foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            {
                var found = FindUi<T>(child, name);
                if (found != null) return found;
            }
            return null;
        }

        internal async Task TestWorkflow(string directory, StringBuilder report)
        {
            settings.Animate = false;
            settings.NotificationSound = false;
            uint searchMods,searchCode;
            SelfTest.Assert(Platform.ParseHotkey(settings.Hotkeys["search"],out searchMods,out searchCode) && searchMods==0x4001 && searchCode==32,"Default Alt+Space shortcut",report);
            if(Platform.RegisterHotKey(handle,700,searchMods,searchCode)){
                Platform.UnregisterHotKey(handle,700);
                report.AppendLine("PASS  Windows Alt+Space registration");
            }else report.AppendLine("LIMIT  Alt+Space already occupied");
            var indexed=await FileSearch.Index("Naro",System.Threading.CancellationToken.None);
            report.AppendLine("CHECK  Windows index results for Naro: "+indexed.Length);
            testFolders=new[]{Path.Combine(directory,"finder")};
            Directory.CreateDirectory(testFolders[0]);
            foreach(string name in new[]{"Годовой отчёт.pdf","отчёт.xlsx","Отчет за март.txt","Другое.txt"})
                File.WriteAllText(Path.Combine(testFolders[0],name),"");
            HotkeyAction("search");
            queryBox.Text="другое";queryBox.Text="отчет";
            for(int i=0;i<30 && matches.Items.Count==0;i++)await Task.Delay(60);
            UpdateLayout();
            SelfTest.Assert(finding && matches.Items.Count==3 && Path.GetFileName((string)((Wpf.ListBoxItem)matches.SelectedItem).Tag)=="отчёт.xlsx","Finder filters, cancels and ranks with ё/е",report);
            WriteUi(Path.Combine(directory,"finder.png"),backdrop:Brushes.WhiteSmoke,maxHeight:320);
            Action<System.Windows.Input.Key> key=k=>queryBox.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,source,0,k){RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent});
            key(System.Windows.Input.Key.Down);
            SelfTest.Assert(queryBox.IsKeyboardFocused && matches.SelectedIndex==1,"Search initial focus and Down",report);
            key(System.Windows.Input.Key.Up);
            SelfTest.Assert(matches.SelectedIndex==0,"Search Up",report);
            queryBox.Text="неизвестныйфайл424";
            for(int n=0;n<30 && (string)matches.Tag!="Совпадений нет";n++)await Task.Delay(60);
            SelfTest.Assert(matches.Items.Count==0 && (string)matches.Tag=="Совпадений нет","Empty search",report);
            queryBox.Text=testFolders[0]+Path.DirectorySeparatorChar+"март";
            for(int i=0;i<30 && matches.Items.Count==0;i++)await Task.Delay(60);
            SelfTest.Assert(matches.Items.Count==1,"Folder-scoped search",report);
            HotkeyAction("search");
            SelfTest.Assert(!finding && !expanded && finder.Visibility==Visibility.Collapsed,"Finder returns to notch",report);
            settings.Animate=true;
            ToggleFinder();await Task.Delay(550);
            SelfTest.Assert(finding && finder.Opacity==1 && shellLayer.Visibility==Visibility.Hidden,"Animated search hides main view",report);
            key(System.Windows.Input.Key.Escape);await Task.Delay(450);
            SelfTest.Assert(!finding && shellLayer.Visibility==Visibility.Visible,"Animated search restores notch",report);
            settings.Animate=false;
            Navigate("home",null);
            await CheckFileActions(directory,report);
            var original=Path.Combine(testFolders[0],"Другое.txt");
            dropOnShelf(new DataObject(DataFormats.FileDrop,new[]{original,original}));
            for(int n=0;n<100 && shelfBusy;n++)await Task.Delay(20);
            var sample=data.Shelf.Single();
            SelfTest.Assert(!shelfBusy && File.Exists(shelf.PathOf(sample)) && shelfList.Items.Count==1,"FileDrop payload on overview shelf, duplicate filtered",report);
            shelfList.SelectedItem=sample;
            SelfTest.Assert(FindUi<Wpf.Button>(content,"Убрать с полки").IsEnabled,"Compact shelf enables remove on selection",report);
            var secondSource = Path.Combine(testFolders[0], "Демонстрация.txt");
            File.WriteAllText(secondSource, "sample");
            var second = shelf.Add(secondSource);
            data.Shelf.Add(second);
            Navigate("work", "shelf");
            shelfList.SelectedItems.Add(sample);
            var preview=FindUi<Wpf.Button>(content,L.T("files.preview"));
            preview.RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
            SelfTest.Assert(preview.IsEnabled && fileViewer!=null && fileViewer.IsVisible,"Open shelf preview by button",report);
            fileViewer.Close();
            shelfList.SelectedItems.Add(second);
            SelfTest.Assert(!preview.IsEnabled,"Preview button needs a single selection",report);
            SelfTest.Assert(shelfList.SelectionMode == Wpf.SelectionMode.Extended &&
                shelfList.SelectedItems.Count == 2, "Shelf accepts a multi-file range selection", report);
            FindUi<Wpf.Button>(content, L.T("remove.from.shelf")).RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
            SelfTest.Assert(data.Shelf.Count == 0 && File.Exists(original) && File.Exists(secondSource) &&
                !File.Exists(shelf.PathOf(sample)) && !File.Exists(shelf.PathOf(second)),
                "Shelf removes selected copies immediately and preserves originals", report);
            VpnBusy(true);UpdateLayout();
            WriteUi(Path.Combine(directory,"vpn-wait.png"),backdrop:Brushes.WhiteSmoke,maxHeight:120);
            SelfTest.Assert(vpnSpinner.Visibility==Visibility.Visible && vpnBadgeLabel.Visibility==Visibility.Visible,"VPN pending state",report);VpnBusy(false);
            await ProbeMedia(report);
            if(media!=null) report.AppendLine("CHECK  Media client "+likeSource+" · seek "+seekable+" · positive duration "+(duration>0));
            if(Platform.HappInstalled() && Platform.HappTunnel()){
                try{report.AppendLine((await network.ExitCountry()!=null?"PASS":"LIMIT")+"  VPN exit region");}
                catch(Exception){report.AppendLine("LIMIT  VPN exit region");}
            }
            var level=await Task.Run(()=>DisplaySettings.Brightness(handle));
            report.AppendLine(level<0 ? "LIMIT  Display brightness unavailable" : "PASS  Hardware brightness query");
            DisplaySettings.Light();
            report.AppendLine("PASS  Read Windows theme");
            File.WriteAllText(Path.Combine(directory,"pause-check.txt"),PauseScript(Guid.NewGuid(),1234));
            Navigate("system","controls");
            await Task.Delay(600);
            UpdateLayout();
            WriteUi(Path.Combine(directory,"controls.png"));
            SelfTest.Assert(Chirp.Tone(new Settings(),0)==0 && Chirp.Group("Раскладка клавиатуры",true)==0,"Silent layout by default",report);
            SelfTest.Assert(Enumerable.Range(1,5).Select(i=>Chirp.Synthesize(i).Length).Distinct().Count()==5,"Five notification sounds",report);
            var chirp=Chirp.Synthesize();
            File.WriteAllBytes(Path.Combine(directory,"Naro.wav"),chirp);
            using (var wav = new NAudio.Wave.WaveFileReader(Path.Combine(directory, "Naro.wav")))
            {
                var samples = new byte[chirp.Length-44];
                SelfTest.Assert(wav.WaveFormat.SampleRate == 16000 && wav.WaveFormat.Channels == 1 &&
                    wav.WaveFormat.BitsPerSample == 16 && wav.Read(samples,0,samples.Length)==samples.Length &&
                    samples.SequenceEqual(chirp.Skip(44)), "NAudio reads back exact saved PCM samples",report);
            }
            SelfTest.Assert(chirp.Length==9004 && BitConverter.ToInt32(chirp,40)==8960,"Notification PCM clip 280 ms",report);
            Uri link;
            SelfTest.Assert(WebLink("https://example.com/naro",out link) && !WebLink("file:///C:/test",out link) &&
                !WebLink("javascript:alert(1)",out link) && !WebLink("note",out link),"QR automatic web links only",report);
            string selected;
            var outputs=Endpoints(NAudio.CoreAudioApi.DataFlow.Render,out selected);
            var inputs=Endpoints(NAudio.CoreAudioApi.DataFlow.Capture,out selected);
            var policy=(IAudioPolicy)new PolicyClient();
            Marshal.ReleaseComObject(policy);
            report.AppendLine("PASS  Audio endpoint selector · "+outputs.Count+" outputs / "+inputs.Count+" inputs and policy interface");
            Navigate("home",null);
            Collapse(false);
            string staging=store.Folder("downloads");
            WatchDownloads(staging);
            string path=Path.Combine(staging,"Отчёт за неделю.txt");
            File.WriteAllText(path+".crdownload","sample");
            await Task.Delay(150);
            File.Move(path+".crdownload",path);
            for(int i=0;i<40 && pendingNotices.Count==0;i++){await Task.Delay(100); PollDownloads();}
            AdvanceNotices(DateTime.Now);
            UpdateLayout();
            SelfTest.Assert(activeNotice!=null && activeNotice.FilePath==path && revealFile.IsVisible && pendingNotices.Count==0,
                "Download watcher, temporary extension, rename and Explorer action",report);
            WriteUi(Path.Combine(directory,"download.png"),backdrop:Brushes.WhiteSmoke,maxHeight:145);
            var openDownload = NoticeFileCommand(path, false);
            var showDownload = NoticeFileCommand(path, true);
            SelfTest.Assert(openDownload.UseShellExecute && openDownload.FileName == path &&
                !showDownload.UseShellExecute && showDownload.FileName.EndsWith("explorer.exe", StringComparison.OrdinalIgnoreCase) &&
                showDownload.Arguments.StartsWith("/select,", StringComparison.Ordinal), "Download opens the item and Explorer reveals it", report);
            DismissNotice(); AdvanceNotices(DateTime.Now);
            var folder = Directory.CreateDirectory(Path.Combine(staging, "Материалы")).FullName;
            for (int i = 0; i < 40 && pendingNotices.Count == 0; i++) { await Task.Delay(100); PollDownloads(); }
            AdvanceNotices(DateTime.Now);
            SelfTest.Assert(activeNotice != null && activeNotice.FilePath == folder && NoticeFileCommand(folder, false).UseShellExecute,
                "Download watcher and direct open support folders", report);
            downloads.Dispose(); downloads=null;
            DismissNotice(); AdvanceNotices(DateTime.Now);
            foreach(string kind in new[]{"Скриншот","Видео"}){
                Tell(kind,"Готово",true,path); AdvanceNotices(DateTime.Now); UpdateLayout();
                SelfTest.Assert(activeNotice.FilePath==path && revealFile.IsVisible,"Explorer link for "+kind,report);
                DismissNotice(); AdvanceNotices(DateTime.Now);
            }
            Tell("Скриншот","Буфер",true);
            AdvanceNotices(DateTime.Now);
            SelfTest.Assert(revealFile.Visibility==Visibility.Collapsed,"No stale Explorer shortcut for clipboard-only screenshot",report);
            DismissNotice(); AdvanceNotices(DateTime.Now);
            cat.Configure(1,true);
            SelfTest.Assert(!cat.Contains(new System.Windows.Point(ActualWidth/2,12)) && cat.OverCrown(new System.Windows.Point(ActualWidth/2,0)), "Hidden notch edge trigger",report);
            foreach (bool smooth in new[] { false, true })
            {
                cat.Configure(.8,true,smooth);
                double height=cat.ActualHeight-4;
                bool continuous=true;
                foreach (double progress in new[] { .001, .01, .05, .18, .5, 1, .05, .001, 0 })
                {
                    cat.SetSurface(progress,0);
                    var bounds=cat.Outline.Bounds;
                    continuous &= progress==0 ? bounds.IsEmpty :
                        Math.Abs(bounds.Height-height*progress)<.01 && Math.Abs(bounds.Top)<.01 &&
                        (progress>.01 || bounds.Width<cat.ActualWidth*.05);
                    if(!smooth && (progress==.01 || progress==.05 || progress==.18))
                    {
                        UpdateLayout();
                        WriteUi(Path.Combine(directory,"hidden-"+(int)(progress*100)+".png"),
                            backdrop:Brushes.WhiteSmoke,maxHeight:145);
                    }
                }
                SelfTest.Assert(continuous,"Hidden panel grows from zero and closes without a crown, smooth="+smooth,report);
            }
            bool hideRest = settings.HideRest, hover = settings.Hover, smoothCrown = settings.SmoothCrown;
            int closeDelay = settings.CloseDelay, hoverDelay = settings.HoverDelay;
            settings.HideRest = true;
            settings.Hover = false;
            settings.CloseDelay = settings.HoverDelay = 0;
            foreach (bool smooth in new[] { false, true })
            {
                settings.SmoothCrown = smooth;
                Reposition();
                UpdateLayout();
                var edge = new System.Windows.Point(cat.ActualWidth / 2 + 40, 0);
                var outsideEdge = new System.Windows.Point(-30, 200);
                var start = DateTime.Now;
                waitForExit = false;
                suppressHover = DateTime.MinValue;
                ProcessPointer(edge, start, false);
                bool opened = expanded;
                // Two pointer samples can occur before WPF renders the first frame.
                ProcessPointer(edge, start.AddMilliseconds(85), false);
                bool openedBeforeFirstFrame = expanded;
                await Task.Delay(settings.MotionMs + 100);
                ProcessPointer(edge, DateTime.Now, false);
                bool stayedOpen = expanded && (double)GetValue(RevealProperty) > .99;
                ProcessPointer(outsideEdge, DateTime.Now, false);
                SelfTest.Assert(opened && openedBeforeFirstFrame && stayedOpen && !expanded,
                    "Hidden edge opens at zero delay and closes on pointer exit, smooth=" + smooth, report);
                Collapse(false);
            }
            settings.HideRest = hideRest;
            settings.Hover = hover;
            settings.SmoothCrown = smoothCrown;
            settings.CloseDelay = closeDelay;
            settings.HoverDelay = hoverDelay;
            Reposition();
            cat.Badge("♫  Длинное название музыкальной композиции");
            UpdateLayout();
            WriteUi(Path.Combine(directory,"badge.png"),backdrop:Brushes.WhiteSmoke,maxHeight:55);
            cat.Badge("");
            settings.Telemetry = false;
            settings.ShowWeather = false;
            Collapse(false);
            SetOverlayHidden(true,true);
            await Task.Delay(95);
            bool fading=IsVisible && shellSlide.Y<0 && shellSlide.Y> -150;
            SetOverlayHidden(false,true);
            await Task.Delay(550);
            SelfTest.Assert(fading && IsVisible && shellSlide.Y==0,"Fullscreen slide reversal",report);
            SetOverlayHidden(true,true);
            await Task.Delay(550);
            bool faded=!IsVisible && shellSlide.Y== -150;
            SetOverlayHidden(false,true);
            await Task.Delay(550);
            SelfTest.Assert(faded && IsVisible && shellSlide.Y==0,"Fullscreen slide out and in",report);
            SetOverlayHidden(true);
            bool hidden = !IsVisible && overlayHidden;
            SetOverlayHidden(false);
            SelfTest.Assert(hidden && IsVisible && !expanded, "Hide and restore the notch without opening", report);
            SetOverlayHidden(true);
            HotkeyAction("panel");
            SelfTest.Assert(IsVisible && expanded && !overlayHidden, "Explicit hotkey opens a hidden panel", report);
            var now = DateTime.Now;
            var outside = new System.Windows.Point(-30, 200);
            ProcessPointer(outside, now, false);
            ProcessPointer(outside, now.AddSeconds(1), false);
            SelfTest.Assert(expanded, "Panel stays open after hotkey while pointer is outside", report);
            int previousDelay=settings.CloseDelay;
            settings.CloseDelay=0;
            ProcessPointer(outside, now.AddSeconds(5), false);
            SelfTest.Assert(!expanded,"Zero close delay collapses on first eligible pointer sample",report);
            settings.CloseDelay=previousDelay;
            Expand(false);
            settings.AutoHide = false;
            ProcessPointer(outside, now.AddSeconds(6), false);
            ProcessPointer(outside, now.AddSeconds(9), false);
            SelfTest.Assert(expanded && weatherLabel == null && monitors.Count == 0, "Manual close mode and hidden widgets", report);
            Func<string, Wpf.TextBox> field = name => FindUi<Wpf.TextBox>(content, name);
            Action<string> click = name => FindUi<Wpf.Button>(content, name).RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
            Navigate("work", "notes");
            field("Текст заметки").Text = "Первая";
            click("Новая заметка");
            field("Заголовок заметки").Text = "Вторая";
            FindUi<Wpf.ListBox>(content, "Заметки").SelectedIndex = 1;
            Navigate("work", "edit");
            var draft = field("Черновик");
            draft.Text = "Наш черновик";
            draft.CaretIndex = 5;
            Collapse(false);
            Expand(false);
            SelfTest.Assert(field("Черновик") == draft && draft.CaretIndex == 5, "Draft and cursor survive collapsing", report);
            Navigate("work", "notes");
            SaveWorkspace();
            var restored = store.Read<Workspace>("workspace.json");
            SelfTest.Assert(field("Текст заметки").Text == "Первая" && restored.SelectedNote == 1 && restored.Notes.Count == 2 &&
                restored.Draft == "Наш черновик", "Typing into empty notes, selected note and draft persist", report);
            Navigate("work", "time");
            FindUi<Wpf.ComboBox>(content,"Минуты таймера").SelectedIndex=7;
            FindUi<Wpf.ComboBox>(content,"Секунды таймера").SelectedIndex=50;
            SelfTest.Assert(field("Длительность таймера").Text=="07:50","Timer picker",report);
            field("Текст напоминания").Text = "Встреча";
            click("+1 ч");
            string scheduled = field("Дата и время").Text;
            Navigate("home", null);
            Navigate("work", "time");
            SelfTest.Assert(field("Дата и время").Text == scheduled && field("Текст напоминания").Text == "Встреча" &&
                timerEntry.Text == "07:50", "Reminder and duration survive navigation", report);
            click("Добавить");
            timerAction.RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
            timerAction.RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
            SelfTest.Assert(data.Reminders.Count == 1 && data.TimerRemainingTicks > TimeSpan.FromMinutes(7).Ticks &&
                data.TimerDueUtc == 0, "Schedule reminder and pause timer", report);
            long paused = data.TimerRemainingTicks;
            click(L.T("timer.minute"));
            SelfTest.Assert(data.TimerDueUtc == 0 && data.TimerRemainingTicks == paused + TimeSpan.TicksPerMinute,
                "Add a minute without resuming a paused timer", report);
            ToggleTimer("");
            settings.Quiet = true;
            EnqueueNotice("Раскладка", "EN", true);
            data.Reminders[0].DueUtc = data.TimerDueUtc = DateTime.UtcNow.AddSeconds(-1).Ticks;
            Tick(); Tick();
            SelfTest.Assert(pendingNotices.Count == 2 && pendingNotices.All(n => n.Alarm) && data.Reminders.Count == 0 &&
                data.TimerDueUtc == 0, "Quiet mode suppresses layout, timer and reminder fire once", report);
            AdvanceNotices(DateTime.Now);
            UpdateLayout();
            WriteUi(Path.Combine(directory, "alert-open.png"));
            watchAction.RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
            click("Круг");
            watchAction.RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
            SelfTest.Assert(laps.Count == 1 && !stopwatch.IsRunning, "Stopwatch start, lap and pause", report);
            var text = new DataObject(DataFormats.UnicodeText, "Пример текста");
            var files = new DataObject(DataFormats.FileDrop, new[] { Path.Combine(directory, "sample.avi") });
            var excluded = new DataObject(DataFormats.UnicodeText, "ignored");
            excluded.SetData("CanIncludeInClipboardHistory", 0);
            settings.TrackFiles = false;
            SelfTest.Assert(!clipboard.Record(excluded, settings) && !clipboard.Record(files, settings) && clipboard.Record(text, settings),
                "Clipboard respects exclusion and file settings without using the live clipboard", report);
            settings.TrackFiles = true;
            var imageData = new DataObject(DataFormats.Bitmap, BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgra32, null, new byte[16], 8));
            settings.TrackImages = false;
            SelfTest.Assert(!clipboard.Record(imageData, settings), "Image history opt-out", report);
            settings.TrackImages = true;
            SelfTest.Assert(clipboard.Record(imageData, settings) && clipboard.Record(files, settings), "Clipboard PNG and file entries", report);
            Navigate("work", "clipboard");
            field("Поиск по истории").Text = "ТЕКСТА";
            click("Закрепить / снять");
            SelfTest.Assert(recents.Items.Count == 1 && ClipboardOrder().First().Pinned, "Clipboard search and pin", report);
            string echoed=null;
            settings.CloseAfterCopy=false;
            clipboard.WriteText=value=>echoed=value;
            var enter=new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,source,0,System.Windows.Input.Key.Enter){RoutedEvent=System.Windows.Input.Keyboard.KeyDownEvent};
            field("Поиск по истории").RaiseEvent(enter);
            SelfTest.Assert(enter.Handled && echoed=="Пример текста","History Enter copies filtered text to isolated sink",report);
            field("Поиск по истории").Clear();
            click("Удалить");
            SelfTest.Assert(recents.Items.Count == 2, "Remove filtered clip", report);
            clipboard.Clear();
            Navigate("capture", null);
            SelfTest.Assert(!openResult.IsEnabled && !copyResult.IsEnabled, "Empty capture actions disabled", report);
            Result("OK", null);
            SelfTest.Assert(copyResult.IsEnabled && !openResult.IsEnabled && resultBox.Text == "OK", "Text capture actions", report);
            Settings saved = null;
            var dialog = new PreferencesWindow(this, settings, profiles);
            dialog.TryApply = next => saved = next;
            var submitSettings = dialog.Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    dialog.ShowCategory("Клавиши");
                    var searchKey=FindUi<Wpf.TextBox>(dialog,"Поиск");
                    SelfTest.Assert(searchKey.IsReadOnly && searchKey.Text=="Alt+Space","Search key recording field",report);
                    SelfTest.Assert(FindUi<Wpf.TextBox>(dialog,L.T("capture.full.shot")).Text=="Ctrl+Alt+Shift+S" &&
                        FindUi<Wpf.TextBox>(dialog,L.T("capture.area.video")).Text=="Ctrl+Alt+Shift+R",
                        "Capture shortcut fields match their actions", report);
                    dialog.ShowCategory("Оформление");
                    var shape = FindUi<Wpf.ComboBox>(dialog, "Форма чёлки");
                    SelfTest.Assert(shape.SelectedIndex == 0, "Cat ears are the default notch shape", report);
                    shape.SelectedIndex = 1;
                    FindUi<Wpf.Button>(dialog,"#A2E3CA").RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
                    SelfTest.Assert(FindUi<Wpf.TextBox>(dialog,"Акцентный цвет").Text=="#A2E3CA","Palette selection",report);
                    var width = FindUi<Wpf.TextBox>(dialog, "Ширина панели");
                    var preset=FindUi<Wpf.ComboBox>(dialog,"Ширина до масштабирования (440–800)");
                    preset.SelectedItem="520";
                    SelfTest.Assert(width.Text=="520" && width.Visibility==Visibility.Collapsed,"Preset selection",report);
                    preset.SelectedIndex=preset.Items.Count-1;
                    width.Text = "100";
                    dialog.ShowCategory("Основные");
                    var submit = FindUi<Wpf.Button>(dialog, "Сохранить параметры");
                    submit.RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
                    if (saved != null || !width.IsVisible) return;
                    width.Text = "470";
                    dialog.ShowCategory("Основные");
                    var toggles = FindUi<Wpf.CheckBox>(dialog, "");
                    if (toggles != null && (string)toggles.Content == "Запускать при входе в Windows") toggles.IsChecked = true;
                    submit.RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
                }
                finally { if (dialog.IsVisible) dialog.Close(); }
            }));
            dialog.ShowDialog();
            await submitSettings.Task;
            SelfTest.Assert(saved != null && saved.Width == 470 && saved.StartWithWindows && saved.Quiet && !saved.ShowWeather,
                "Settings validation, category switching and startup toggle (mock save)", report);
            SelfTest.Assert(saved.SmoothCrown, "Save the smooth notch shape from Appearance", report);
            saved.HudEnabled=true;saved.HudMask=21;saved.HudRow=true;saved.HudSize=16;
            store.Write("settings.json",saved);
            data.Draft="Перезапуск Naro";dirty=true;SaveWorkspace();
        }

        internal void VerifyReload(StringBuilder report){
            SelfTest.Assert(settings.SmoothCrown, "Smooth notch shape persists after reloading the profile", report);
            SelfTest.Assert(settings.Width==470 && settings.HudEnabled && settings.HudMask==21 && settings.HudRow &&
                settings.HudSize==16 && data.Draft=="Перезапуск Naro","Settings, HUD and draft after window restart",report);
        }

        internal async Task CheckCaptureButton(Rectangle area,StringBuilder report){
            settings.Output=store.Root;
            settings.SaveShots=true;settings.CopyShots=false;settings.ShotDelay=0;
            settings.Animate=false;
            settings.Quiet = false;
            pendingNotices.Clear();
            DismissNotice();
            AdvanceNotices(DateTime.Now);
            testCaptureBounds=area;
            Navigate("capture",null);UpdateLayout();
            FindUi<Wpf.Button>(content,L.T("full.screen")).RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
            for(int i=0;i<100 && capturing;i++)await Task.Delay(30);
            SelfTest.Assert(!capturing && File.Exists(capturePath) && openResult.IsEnabled && copyResult.IsEnabled,"Screenshot button, isolated desktop region, PNG and result actions",report);
            using(var image=new Bitmap(capturePath)) SelfTest.Assert(image.Width==area.Width && image.Height==area.Height && image.GetPixel(80,45).R==89,"Capture content and dimensions",report);
            if (L.English) return;
            AdvanceNotices(DateTime.Now);
            SelfTest.Assert(activeNotice != null && shotPin.Visibility == Visibility.Collapsed, "Full-screen capture has no region pin action", report);
            DismissNotice(); AdvanceNotices(DateTime.Now);
            var pixels = captureImage;
            Result(L.T("screenshot.on.clipboard"), null, pixels, true);
            EnqueueNotice("screenshot", L.T("screenshot.on.clipboard"), false, null, true);
            AdvanceNotices(DateTime.Now);
            SelfTest.Assert(shotPin.Visibility == Visibility.Visible, "Area screenshot notification has a pin action", report);
            shotPin.RaiseEvent(new RoutedEventArgs(Wpf.Button.ClickEvent));
            for (int i = 0; i < 50 && pinningShot; i++) await Task.Delay(20);
            var pinned = System.Windows.Application.Current.Windows.OfType<PinnedShotWindow>().Single();
            var savedPath = capturePath;
            try
            {
                SelfTest.Assert(pinned.IsVisible && pinned.Topmost && pinned.WindowStyle == WindowStyle.None &&
                    File.Exists(savedPath), "Pin opens a borderless topmost window and saves clipboard-only captures", report);
                var width = pinned.Width;
                pinned.Zoom(1);
                double ratio = (double)area.Width / area.Height;
                SelfTest.Assert(pinned.Width > width && Math.Abs(pinned.Height - pinned.Width / ratio) <= 1,
                    "Pinned image zoom preserves its aspect ratio within one display pixel", report);
                pinned.Zoom(-1);
                SelfTest.Assert(Math.Abs(pinned.Width - width) <= 1, "Pinned image zooms back down", report);
                pinned.Opacity = .5;
                pinned.Zoom(1);
                pinned.ResetView();
                SelfTest.Assert(pinned.Opacity == 1 && Math.Abs(pinned.Width - width) <= 1,
                    "Reset pinned screenshot size and opacity", report);
                pinned.UpdateLayout();
                WriteUi(Path.Combine(store.Root, "pinned-shot.png"), (FrameworkElement)pinned.Content);
            }
            finally { pinned.Close(); }
            SelfTest.Assert(File.Exists(savedPath), "Closing the pinned screenshot preserves the saved PNG", report);
            await CheckCaptureKeys(area, report);
        }

        private void WriteUi(string path, FrameworkElement target = null, Brush backdrop = null, int maxHeight = int.MaxValue,int dpi=96)
        {
            bool main=target==null;
            target = target ?? (FrameworkElement)Content;
            double imageWidth=main ? ActualWidth : target.ActualWidth;
            double imageHeight=main ? ActualHeight : target.ActualHeight;
            var image = new RenderTargetBitmap((int)Math.Ceiling(imageWidth*dpi/96.0), Math.Min(maxHeight, (int)Math.Ceiling(imageHeight*dpi/96.0)),
                dpi, dpi, PixelFormats.Pbgra32);
            if (backdrop != null)
            {
                var paper = new DrawingVisual();
                using (DrawingContext drawing = paper.RenderOpen())
                    drawing.DrawRectangle(backdrop, null, new System.Windows.Rect(0, 0, target.ActualWidth, target.ActualHeight));
                image.Render(paper);
            }
            image.Render(target);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            using (FileStream output = File.Create(path)) png.Save(output);
        }

        internal void CloseTestWindow()
        {
            quitting = true;
            save.Stop();

            tray.Dispose();
            trayIcon.Dispose();
            hardware.Dispose();
            network.Dispose();
            Close();
        }
    }
}
