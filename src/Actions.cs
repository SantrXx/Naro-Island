using System;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using Rectangle = System.Drawing.Rectangle;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private string OutputFolder(){return Store.MediaFolder(settings);}
        private string EditorFolder()
        {
            return Directory.CreateDirectory(store.FileAt("Editor")).FullName;
        }

        private void OpenOutput()
        {
            Safe(L.T("recordings.folder"), () => OpenPath(Directory.CreateDirectory(File.Exists(capturePath)?Path.GetDirectoryName(capturePath):OutputFolder()).FullName));
        }

        private void OpenPath(string value)
        {
            Safe(L.T("open"), () =>
            {
                using (Process process = Process.Start(new ProcessStartInfo(value) { UseShellExecute = true })) { }
            });
        }

        private bool Confirm(string message, string accept=null, Window owner=null)
        {
            dialogDepth++;
            try
            {
                var dialog = new ToolDialog
                {
                    Owner = owner??this, Title = L.T("dialog.confirm"), ShowInTaskbar = false,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner,
                    SizeToContent = SizeToContent.Height, Width = 380,
                    ResizeMode = ResizeMode.NoResize
                };
                var yes = Ui.Button(accept??L.T("confirm.yes"), () => dialog.DialogResult = true);
                var no = Ui.Button(L.T("confirm.no"), () => dialog.DialogResult = false, true);
                no.IsCancel = true;
                var text = Ui.Text(message);text.TextWrapping=System.Windows.TextWrapping.Wrap;
                dialog.Content = new System.Windows.Controls.Border
                {
                    Padding = new Thickness(18), Child = Ui.Stack(text, Ui.Row(no, yes))
                };
                text.Margin = new Thickness(0,0,0,14);
                dialog.Loaded += (s,e) => no.Focus();
                return dialog.ShowDialog() == true;
            }
            finally { dialogDepth--; }
        }

        private bool Choose(FileDialog picker)
        {
            dialogDepth++;
            try { return picker.ShowDialog(this) == true; }
            finally { dialogDepth--; }
        }

        private void Safe(string title, Action run)
        {
            try { run(); }
            catch (Exception ex) { Tell(title, ex.Message, true); }
        }

        private async Task<bool> WriteClipboard(Action action)
        {
            for (int attempt = 0; attempt < 8; attempt++)
            {
                try { action(); return true; }
                catch (ExternalException) { }
                await Task.Delay(45);
            }
            SetStatus(L.T("the.clipboard.is.busy.try.copying"));
            return false;
        }

        private async Task CopyText(string text)
        {
            if (!string.IsNullOrEmpty(text) && await WriteClipboard(() => Clipboard.SetText(text)))
                SetStatus(L.T("text.copied.to.the.clipboard"));
        }

        private void Power(string action, string prompt)
        {
            if (action != "lock" && (video != null || voice != null || shelfBusy || voiceProcessing || capturing))
            {
                Tell("power", L.T("wait.for.recording.or.file.processing"), true);
                return;
            }
            if (prompt.Length == 0 || Confirm(prompt))
                Safe(L.T("power"), () => { SaveWorkspace();
                    if(dirty && action!="lock")throw new IOException(L.T("save.your.naro.data.first"));
                    Platform.Power(action); });
        }

        internal static bool WebLink(string text,out Uri link)
        {
            return Uri.TryCreate(text.Trim(),UriKind.Absolute,out link) &&
                (link.Scheme==Uri.UriSchemeHttp || link.Scheme==Uri.UriSchemeHttps) &&
                !string.IsNullOrEmpty(link.Host) && string.IsNullOrEmpty(link.UserInfo);
        }

        private Rectangle? testCaptureBounds;
        private Rectangle lastArea;
        private async Task RunCapture(string action, bool entire)
        {
            if (quitting || dialogDepth > 0) return;
            if(finding)CloseFinder(false);
            if (action == "video" && video != null)
            {
                video.Stop(); SetStatus(L.T("saving.video")); return;
            }
            if (capturing) return;
            if (action=="video" && (settings.Format=="MP4" || settings.Format=="MKV"))
            {
                try { if(!await EnsureEncoder())return; }
                catch(Exception ex){Tell(L.T("ext.failed"),ex.Message,true);return;}
            }
            if(action=="video" && settings.RecordAudio){
                if((!settings.SkipConfirmations || settings.Format=="AVI") && !Confirm(settings.Format=="AVI"?L.T("rec.avi"):L.T("rec.source")+" · "+SourceDescription()))return;
            }
            capturing = true;
            Rectangle screen = string.IsNullOrEmpty(settings.CaptureScreen)
                ? Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds
                : Platform.GetScreen(settings.CaptureScreen).Bounds;
            if(testMode && testCaptureBounds.HasValue)screen=testCaptureBounds.Value;
            Collapse(false);
            // Give WPF a frame to retire the expanded surface before hiding the HWND.
            if(!expanded && IsVisible)await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ContextIdle);
            Hide();
            if(hud!=null)hud.Hide();
            suppressHover = DateTime.Now.AddSeconds(1.3);
            try
            {
                await Task.Delay(130 + (action == "shot" ? settings.ShotDelay * 1000 : 0));
                if (quitting) return;
                var area = screen;
                if (action == "video" && entire)
                {
                    StartVideo(area);
                    return;
                }
                using (var snapshot = Capture.Snapshot(screen, false))
                {
                    if (!entire)
                    {
                        string title = action == "ocr" ? L.T("recognize.text") : action == "qr" ? L.T("qr.code") :
                            action == "video" ? L.T("screen.recording") : L.T("screenshot");
                        var picker = new AreaPicker(snapshot, screen, title, settings.Animate, lastArea);
                        if (picker.ShowDialog() != true) return;
                        lastArea = area = picker.DesktopArea;
                        if (action == "video")
                        {
                            await Task.Delay(130);
                            if (!quitting) StartVideo(area);
                            return;
                        }
                    }
                    var crop = new Rectangle(area.X - screen.X, area.Y - screen.Y, area.Width, area.Height);
                    using (var bitmap = snapshot.Clone(crop, snapshot.PixelFormat))
                    {
                        if (action == "shot")
                        {
                            var image = Capture.ImageFrom(bitmap);
                            bool copied = settings.CopyShots && await WriteClipboard(() => Clipboard.SetImage(image));
                            string path = null;
                            if (settings.SaveShots || !copied)
                            {
                                path = store.MediaPath(settings, L.T("snapshot"), ".png",settings.ShotFolder);
                                await Task.Run(() => bitmap.Save(path, ImageFormat.Png));
                            }
                            Result(path ?? L.T("screenshot.on.clipboard"), path, image, !entire);
                            Tell("screenshot", path == null ? L.T("screenshot.copied.to.the.clipboard") :
                                copied ? L.T("png.saved.and.screenshot.copied") :
                                settings.CopyShots ? L.T("clipboard.busy.screenshot.saved.as.png") : L.T("png.saved.in.the.recordings.folder"), true,path,!entire);
                        }
                        else
                        {
                            string result = action == "ocr"
                                ? await Capture.Recognize(bitmap, settings.OcrLanguage)
                                : await Task.Run(() => Capture.ReadQr(bitmap));
                            if (string.IsNullOrWhiteSpace(result))
                            {
                                Tell(action == "ocr" ? "screen.text" : "QR", action == "ocr" ? L.T("no.text.found.in.the.selection") : L.T("no.qr.code.found.in.the"), true);
                                return;
                            }
                            Result(result, null);
                            Uri link;
                            if(action=="qr" && WebLink(result,out link)){
                                using(Process.Start(new ProcessStartInfo(link.AbsoluteUri){ UseShellExecute=true })){}
                                Tell("QR", L.T("link.opened.in.the.browser"), true);
                                return;
                            }
                            bool copied = await WriteClipboard(() => Clipboard.SetText(result));
                            Tell(action == "ocr" ? "screen.text" : "QR", copied
                                ? L.T("result.copied.to.the.clipboard") : L.T("the.result.is.available.on.the"), true);
                        }
                    }
                }
            }
            catch (Exception e) { Tell("capture", e.Message, true); }
            finally
            {
                capturing = false;
                if(hud!=null && !quitting && !(video!=null && settings.HideRecording))hud.Show();
                UpdateOverlayVisibility();
            }
        }

        private async void StartVideo(Rectangle area)
        {
            try
            {
                string ext=settings.Format=="MP4" ? ".mp4" : settings.Format=="MKV" ? ".mkv" : ".avi";
                string path = store.MediaPath(settings, L.T("screen"), ext,settings.VideoFolder);
                var active = new ScreenRecorder(area, path, settings.Fps, settings.VideoWidth, settings.RecordCursor, settings.Quality,settings.RecordAudio && ext!=".avi"?settings:null);
                video = active;
                if(settings.ShowRecordingPanel && settings.RecordAudio && ext!=".avi")ShowRecorderIndicator(active);
                UpdateMode();
                try { path = await active.Completion; }
                finally {
                    video = null;
                    active.Dispose();
                    if(stoppingFromTray){
                        stoppingFromTray=false;
                        waitForExit=true;
                        hoverAt=DateTime.MinValue;
                        suppressHover=DateTime.Now.AddSeconds(1);
                        if(!expanded)AnimateShell(RevealProperty,0,false);
                    }
                    if(!quitting && hud!=null && !hud.IsVisible)hud.Show();
                    UpdateMode();
                    UpdateOverlayVisibility();
                }
                if (quitting) return;
                Result(path, path);
                Tell("video", L.T("capture.video.saved", Path.GetFileName(path)), true,path);
            }
            catch (Exception e) { if (!quitting) Tell("video", e.Message, true); }
        }

        private async Task ToggleVoice()
        {
            if (quitting || dialogDepth > 0 || voiceProcessing) return;
            if (voice != null) { voice.Stop(); SetStatus(L.T("finishing.audio.recording")); return; }
            try
            {
                Settings voiceSettings = settings;
                string path = store.MediaPath(settings, L.T("dictation"), ".wav",settings.DictationFolder);
                if(voiceSettings.LocalSpeech && voiceSettings.LocalModel=="TinyASR"){
                    await RecordLive(path,voiceSettings);return;
                }
                var active = new VoiceRecorder(path);
                voice = active;
                UpdateMode();
                try { path = await active.Completion; }
                finally { voice = null; active.Dispose(); }
                if (quitting) return;
                Result(path, path);
                if (!voiceSettings.LocalSpeech && !NetworkServices.CanTranscribe(voiceSettings))
                {
                    Tell("dictation", L.T("wav.saved.add.an.api.key"), true,path);
                    return;
                }
                voiceProcessing = true;
                UpdateMode();
                await Transcribe(path, voiceSettings);
            }
            catch (Exception e)
            {
                if (!quitting) Tell("dictation", e.Message, true);
            }
            finally { voiceProcessing = false; UpdateMode(); }
        }

        private async Task Transcribe(string path, Settings voiceSettings)
        {
            string text;
            var target=Platform.ActiveWindow();
            if(voiceSettings.LocalSpeech){
                var engine=new EnginePackage(voiceSettings.LocalModel);
                var transcript=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                QueueFileJob(L.T("dictation"),(token,progress)=>SpeechEngine.Recognize(engine,path,voiceSettings.VoiceLanguage,-1,"txt",token,progress,false),transcript);
                try{text=await transcript.Task;}
                catch(OperationCanceledException){return;}
            }else text=await network.Transcribe(path, voiceSettings);
            await FinishTranscript(path,target,text);
        }

        private async Task FinishTranscript(string path,IntPtr target,string text)
        {
            if(quitting)return;
            Result(string.IsNullOrWhiteSpace(text) ? path : text, path);
            if (string.IsNullOrWhiteSpace(text))
                Tell("dictation", L.T("no.speech.recognized.wav.saved"), true,path);
            else
            {
                uint sequence = 0;
                bool copied = await WriteClipboard(() =>
                {
                    Clipboard.SetText(text);
                    sequence = Platform.GetClipboardSequenceNumber();
                });
                if (copied) await PasteDictation(target, sequence);
                if (quitting) return;
                Tell("dictation", copied ? L.T("text.copied.to.the.clipboard") : L.T("the.transcript.is.available.on.the"), true,path);
            }
        }

        private async Task RetryVoice()
        {
            if (voiceProcessing || voice != null || quitting) return;
            var picker = new OpenFileDialog { Filter = L.T("wav.recording.wav") };
            if (!Choose(picker)) return;
            try
            {
                if (new FileInfo(picker.FileName).Length > 25 * 1024 * 1024)
                    throw new IOException(L.T("choose.a.wav.file.up.to"));
                voiceProcessing = true;
                UpdateMode();
                await Transcribe(picker.FileName, settings);
            }
            catch (Exception e) { if (!quitting) Tell("dictation", e.Message, true); }
            finally { voiceProcessing = false; UpdateMode(); }
        }

        private System.Windows.Media.Imaging.BitmapSource captureImage;
        private bool captureIsArea;
        private void Result(string result, string path, System.Windows.Media.Imaging.BitmapSource image = null, bool areaShot = false)
        {
            RememberResult(result, path, image, areaShot);
            UpdateMode();
        }

        private void UpdateMode()
        {
            var active = video != null ? video.Clock : voice != null ? voice.Clock : null;
            mode.Text = active == null ? (voiceProcessing ? L.T("transcribing") : settings.Quiet ? L.T("quiet.mode") : L.T("ready")) :
                (video != null ? L.T("video.2") : L.T("voice")) + ClockText(active.Elapsed, false);
            if (video != null && voice != null)
                mode.Text = L.T("video.and.voice") + ClockText(active.Elapsed, false);
            mode.FontFamily=(FontFamily)Application.Current.FindResource(active==null?"UiFont":"DigitFont");
            logoRow.Children[0].Visibility=mode.Text.Length>10?Visibility.Collapsed:Visibility.Visible;
            mode.TextWrapping=TextWrapping.NoWrap;
            UpdateVpnVisibility();
            modeDot.Fill = Ui.Brush(active == null ? (voiceProcessing ? "Accent" : "Mint") : "Red");
            PaintRecording();
            var tip=active == null ? L.T("naro.desktop.assistant") + "  ·  " + Program.Version : L.T("tray.recording",mode.Text);
            if(!quitting && tray.Text!=tip)tray.Text=tip;

            if (voiceButton != null)
            {
                voiceButton.Content = voiceProcessing ? L.T("processing") : voice == null ? L.T("dictation") : L.T("stop");
                voiceButton.IsEnabled = !voiceProcessing;
            }
        }

        private async Task RefreshWeather()
        {
            if (!settings.ShowWeather || weatherPending || quitting) return;
            weatherPending = true;
            lastWeather = DateTime.Now;
            string city = settings.City;
            weatherError = null;
            RefreshLabels();
            try { weather = await network.Weather(city); }
            catch (Exception e) { weatherError = e is InvalidOperationException || e is ArgumentException ? e.Message : L.T("weather.unavailable"); }
            finally
            {
                weatherPending = false;
                if (settings.City != city || !settings.ShowWeather)
                {
                    weather = null; lastWeather = DateTime.MinValue;
                }
                RefreshLabels();
            }
            if (settings.City != city && weatherLabel != null) await RefreshWeather();
        }

        private System.Windows.Controls.Button pingButton,speedButton;
        private async Task TestNetwork(bool speed)
        {
            if (netPending) return;
            string host=settings.PingHost;
            netPending = true;
            if (speed) speedResult = L.T("measuring"); else pingResult = L.T("measuring");
            RefreshLabels();
            try
            {
                if (speed) speedResult = await network.Speed();
                else pingResult = await NetworkServices.PingHost(host);
            }
            catch (Exception e)
            {
                if (speed) speedResult = L.T("measurement.failed"); else pingResult = L.T("host.unreachable");
                SetStatus(e.InnerException == null ? e.Message : e.InnerException.Message);
            }
            finally { netPending = false; if(!speed && settings.PingHost!=host)pingResult=null; RefreshLabels(); }
        }

        private bool UseHapp()
        {
            return settings.VpnClient == "Happ" || (settings.VpnClient != "Windows" &&
                string.IsNullOrWhiteSpace(settings.Vpn) && Platform.HappInstalled());
        }

        private async Task RefreshSystem()
        {
            if (systemBusy || vpnToggling || quitting) return;
            systemBusy = true;
            var observed=settings;
            try
            {
                try
                {
                    if(UseHapp()){
                        bool up=await Task.Run(()=>Platform.HappTunnel());
                        if(observed!=settings || vpnToggling || quitting)return;
                        SetVpnState(up,up?"happ":"",up?L.T("happ.connected"):L.T("happ.disconnected"),"Happ");
                    } else {
                    var found=await Platform.VpnProfiles();
                    if(observed!=settings || vpnToggling || quitting)return;
                    profiles=found;
                    var active = profiles.Where(profile => profile.Connected).Select(profile => profile.Name).ToArray();
                    string fingerprint = string.Join(", ", active);
                    var selected = PreferredVpn();
                    SetVpnState(active.Length>0,fingerprint,active.Length > 0 ? L.T("vpn.connected.profile", fingerprint) : selected != null
                        ? L.T("vpn.disconnected.profile", selected.Name) : profiles.Length > 0 ? L.T("select.a.profile.in.settings") : L.T("no.windows.vpn.profiles"), L.T("vpn.windows.client"));
                    }
                }
                catch { SetVpnState(false,null,L.T("vpn.status.unavailable")); }
                if (expanded && currentPage == "system" && systemPage == "controls" && !bluetoothBusy)
                try { bluetooth = await Platform.Bluetooth(false); }
                catch { bluetooth = BluetoothState.Error; }
            }
            finally { systemBusy = false; RefreshLabels(); }
        }

        private Platform.VpnProfile PreferredVpn()
        {
            if (string.IsNullOrWhiteSpace(settings.Vpn))
                return profiles.FirstOrDefault(profile => profile.Connected) ?? (profiles.Length == 1 ? profiles[0] : null);
            return profiles.FirstOrDefault(profile => string.Equals(profile.Name, settings.Vpn, StringComparison.OrdinalIgnoreCase));
        }

        private async Task ChangeHapp(Func<Task<bool>> read,Func<Task> toggle,int delay)
        {
            if(vpnToggling || quitting)return;
            VpnBusy(true);
            var observed=settings;
            try{
                var initial=await read();
                if(quitting || observed!=settings)return;
                ObserveVpn("Happ",initial);
                await toggle();
                for(int i=0;i<10;i++){
                    await Task.Delay(delay);
                    if(quitting || observed!=settings)return;
                    bool up=await read();
                    if(up!=initial || i==9){
                        SetVpnState(up,up?"happ":"",up?L.T("happ.connected"):L.T("happ.disconnected"),"Happ");
                        if(up==initial)SetStatus(L.T("happ.has.yet.to.confirm.the"));
                        break;
                    }
                }
            }catch(Exception e){if(!quitting)Tell("Happ",e.Message,false);}
            finally{VpnBusy(false);lastSystemCheck=DateTime.MinValue;}
        }

        private async Task ChangeVpn()
        {
            if (vpnToggling) return;
            ignoreDevicesUntil=DateTime.UtcNow.AddSeconds(10);
            if(UseHapp()){
                if(!Platform.HappInstalled()){Tell("Happ",L.T("the.happ.protocol.is.not.registered"),false);return;}
                await ChangeHapp(()=>Task.Run(()=>Platform.HappTunnel()),Platform.BackgroundHapp,450);
                return;
            }
            if (systemBusy) { SetStatus(L.T("windows.is.checking.vpn.status.try")); return; }
            VpnBusy(true);
            try
            {
                var observed=settings;
                profiles = await Platform.VpnProfiles();
                if(observed!=settings || quitting)return;
                var profile = PreferredVpn();
                if (profile == null) throw new InvalidOperationException(L.T("create.a.windows.vpn.profile.and"));
                ObserveVpn(L.T("vpn.windows.client"), profiles.Any(item => item.Connected));
                SetStatus(profile.Connected ? L.T("disconnecting.vpn") : L.T("connecting.vpn"));
                await Platform.ToggleVpn(profile);

            }
            catch (Exception e) { Tell("VPN", e.Message, false); }
            finally { VpnBusy(false); }
            await RefreshSystem();
        }

        private bool bluetoothBusy;
        private async Task ChangeBluetooth()
        {
            if (bluetoothBusy) return;
            bluetoothBusy = true;PaintSwitches();
            try
            {
                bluetooth = await Platform.Bluetooth(true);
                SetStatus("Bluetooth · " + BluetoothLabel(bluetooth));
            }
            catch (Exception e) { Tell("Bluetooth", e.Message, true); }
            finally { bluetoothBusy = false; RefreshLabels(); }
        }

        private bool samplingHardware;
        private async void SampleHardware(bool stale,int mask,bool updateHud)
        {
            if(samplingHardware || quitting)return;
            samplingHardware=true;
            try{
                var reading=await Task.Run(()=>hardware.Read(mask));
                if(quitting)return;
                if(stale)reading[0]=reading[1]=-1;
                metrics=reading;
                if(updateHud && hud!=null && hud.IsVisible)hud.PaintMetrics(reading);
                if(expanded)PaintCounters();
            }catch(Exception){lastHardware=DateTime.MinValue;}
            finally{samplingHardware=false;}
        }

        private void Tick()
        {
            if (quitting) return;
            UpdateOverlayVisibility();
            PollDownloads();
            long now = DateTime.UtcNow.Ticks;
            if (data.TimerDueUtc > 0 && data.TimerDueUtc <= now)
            {
                data.TimerDueUtc = 0;
                Alarm("timer", L.T("time.is.up"));
                SaveWorkspace();
            }
            var due = data.Reminders.Where(item => item.DueUtc <= now).OrderBy(item => item.DueUtc).ToArray();
            foreach (Reminder reminder in due)
            {
                if(!reminder.Advance(now))data.Reminders.Remove(reminder);
                Changed();
                Alarm("reminder", reminder.Text);
            }
            if (due.Length > 0)
            {
                SaveWorkspace();
                if (reminderList != null) reminderList.ItemsSource = data.Reminders.OrderBy(item => item.DueUtc).ToArray();
            }
            bool updateHud=hud!=null && hud.IsVisible && hud.Due;
            if(hud!=null && hud.IsVisible){
                hud.Update(metrics);
                if(!meterNotified && hud.HasAccessError){
                    meterNotified=true;
                    PaintHudKey();
                    Tell("FPS",L.T("fps.access.hint"),true);
                }
            }
            int mask=updateHud?hud.Mask&28:0;
            if(((expanded && monitors.Count!=0) || (!settings.HideRest && settings.CrownWidget=="Загрузка")) && settings.Telemetry)mask=28;
            if(mask!=0)
            {
                bool stale=(DateTime.UtcNow-lastHardware).TotalSeconds>3;
                lastHardware = DateTime.UtcNow;
                SampleHardware(stale,mask,updateHud);

            }
            bool controls = expanded && currentPage == "system" && systemPage == "controls";
            if(expanded && !testMode && DateTime.UtcNow>=nextClientCheck) {
                nextClientCheck=DateTime.UtcNow.AddSeconds(4);
                bool running=VpnClientRunning();
                if(running!=vpnClientRunning){
                    vpnClientRunning=running;
                    lastSystemCheck=DateTime.MinValue;
                    UpdateVpnVisibility();
                }
            }
            bool changedNetwork = networkChangedAt > lastSystemCheck && (DateTime.Now - networkChangedAt).TotalSeconds > 1;
            if (!testMode && !systemBusy && !vpnToggling && (expanded || settings.NotifyVpn) &&
                (changedNetwork || (DateTime.Now - lastSystemCheck).TotalSeconds >= (controls ? 15 : 45)))
            {
                if(changedNetwork) {
                    countryGeneration++;
                    countryRetry=DateTime.MinValue;
                    fetchingCountry=false;
                    countryCode=null;
                }
                lastSystemCheck = DateTime.Now;
                var refresh = RefreshSystem();
            }
            if (!testMode && settings.ShowWeather && ((expanded && weatherLabel != null) || (!settings.HideRest && settings.CrownWidget=="Погода")) && (DateTime.Now - lastWeather).TotalMinutes > 20)
            {
                var refresh = RefreshWeather();
            }
            RefreshLabels();
        }

        private System.Windows.Controls.ListBox reminderList;

        private void Alarm(string title, string message)
        {
            Tell(title, message, true);
            if (settings.NotificationSound && !testMode) Chirp.Play(Chirp.Tone(settings,Chirp.Group(title,false)));
        }

        private bool drawingClocks;
        private void SyncClockFrames()
        {
            bool run=expanded && !quitting && IsVisible &&
                ((stopwatchLabel!=null && stopwatch.IsRunning) ||
                 (data.TimerDueUtc>0 && (timerLabel!=null || (reminderPreview!=null && homeTimerAction.Visibility==Visibility.Visible))));
            if(run==drawingClocks)return;
            drawingClocks=run;
            if(run)CompositionTarget.Rendering+=DrawClockFrame;
            else CompositionTarget.Rendering-=DrawClockFrame;
        }

        private void DrawClockFrame(object sender,EventArgs args)
        {
            if(stopwatchLabel!=null && stopwatch.IsRunning)stopwatchLabel.Text=ClockText(stopwatch.Elapsed,true);
            if(data.TimerDueUtc<=0)return;
            var left=TimeSpan.FromTicks(Math.Max(0,data.TimerDueUtc-DateTime.UtcNow.Ticks));
            if(timerLabel!=null)timerLabel.Text=ClockText(left,true);
            if(reminderPreview!=null && homeTimerAction.Visibility==Visibility.Visible)
                reminderPreview.Text=ClockText(left,true);
        }

        private void RefreshLabels()
        {
            SyncClockFrames();
            if(quitting)return;
            if(video==null && voice==null && settings.CrownWidget=="Кот")cat.Badge("");
            if (!testMode && (settings.FollowArtwork || (expanded && clockHome != null) ||
                (!settings.HideRest && settings.CrownWidget == "Музыка"))) PollMedia();
            if(!expanded && (settings.HideRest || settings.CrownWidget=="Кот") && video==null && voice==null)return;
            UpdateMode();
            string badge="";
            switch(settings.CrownWidget){
                case "Батарея": int level=ReadBattery();badge=level<0?"":level+"%";break;
                case "Часы": badge=DateTime.Now.ToString("HH:mm"); break;
                case "Музыка": badge=string.IsNullOrEmpty(mediaTitle) ? "♫  —" : (isPlaying ? "♫ " : "Ⅱ ")+mediaTitle; break;
                case "Погода": badge=settings.ShowWeather && weather!=null ? weather[1] : "— °C"; break;
                case "Таймер": badge=ClockText(TimeSpan.FromTicks(data.TimerDueUtc>0 ? Math.Max(0,data.TimerDueUtc-DateTime.UtcNow.Ticks) : data.TimerRemainingTicks),false); break;
                case "Загрузка": badge=settings.Telemetry && metrics[0]>=0 ? "CPU "+metrics[0].ToString("0")+"%" : "CPU —"; break;
            }
            if(video!=null || voice!=null)badge="●  "+(video!=null?"REC":"MIC")+"  "+ClockText((video!=null?video.Clock:voice.Clock).Elapsed,false);
            cat.Badge(badge);
            if (!expanded) return;
            if (dateLabel != null) dateLabel.Text = DateTime.Now.ToString("ddd, d MMMM", L.Culture);
            if (weatherLabel != null)
            {
                string location=weather == null ? settings.City ?? "" : weather[0];
                weatherLabel.Text = settings.Width<500 ? location.Split(',')[0] : location;
                weatherTemp.Text = weather == null ? "— °C" : weather[1];
                string forecast = weatherError ?? (weather == null ? (weatherPending ? L.T("loading") : L.T("waiting.for.update")) : weather[2]);
                UpdateWeatherIcon();
                bool compact=settings.Width<500 || battery.Visibility==Visibility.Visible;
                weatherDetails.Text=compact && weatherError==null && weather!=null && weather.Length>4 ? weather[4] : forecast;
                weatherDetails.ToolTip=forecast;
                weatherLabel.ToolTip=location;
            }
            if (reminderPreview != null) { RefreshUpcoming(); SyncClockFrames(); }
            PaintCounters();
            if (layoutLabel != null) layoutLabel.Text = layout ?? "—";
            PaintSwitches();
            if (vpnLabel != null) vpnLabel.Text = vpnToggling?L.T("switching"):vpnState;
            if (bluetoothLabel != null) bluetoothLabel.Text = bluetoothBusy?L.T("switching"):BluetoothLabel(bluetooth);
            if(pingButton!=null)pingButton.IsEnabled=speedButton.IsEnabled=!netPending;
            if (pingLabel != null) pingLabel.Text = pingResult ?? L.T("ready.to.test");
            if (speedLabel != null) speedLabel.Text = speedResult ?? L.T("ready.to.test");
            if (timerLabel != null)
            {
                timerAction.Content = data.TimerDueUtc > 0 ? L.T("pause") : data.TimerRemainingTicks > 0 ? L.T("resume") : L.T("start");
                timerPicker.IsEnabled = data.TimerDueUtc == 0 && data.TimerRemainingTicks == 0;
                watchAction.Content = stopwatch.IsRunning ? L.T("pause") : stopwatch.ElapsedTicks > 0 ? L.T("resume.2") : L.T("start");
                long remaining = data.TimerDueUtc > 0 ? Math.Max(0, data.TimerDueUtc - DateTime.UtcNow.Ticks) : data.TimerRemainingTicks;
                TimeSpan selected;
                if(data.TimerDueUtc==0 && remaining==0 && ReadDuration(timerEntry.Text,out selected))remaining=selected.Ticks;
                timerLabel.Text = ClockText(TimeSpan.FromTicks(remaining),data.TimerDueUtc>0 || data.TimerRemainingTicks>0);
            }
            if (stopwatchLabel != null) stopwatchLabel.Text = ClockText(stopwatch.Elapsed, true);
            RefreshOverview();
        }

        private void PaintCounters(){
            for(int i=0;i<monitors.Count;i++){
                monitors[i].Paint(metrics[i], settings.Animate && expanded);
            }
        }

        private static string ClockText(TimeSpan time, bool fraction)
        {
            string display = time.TotalHours >= 1 ? ((int)time.TotalHours).ToString("00") + ":" + time.ToString(@"mm\:ss")
                : time.ToString(@"mm\:ss");
            return fraction ? display + "." + (time.Milliseconds / 10).ToString("00") : display;
        }

    }
}
