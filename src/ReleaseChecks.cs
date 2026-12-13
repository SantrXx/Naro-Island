using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Naro
{
    internal static partial class SelfTest
    {
        private sealed class Reply : HttpMessageHandler
        {
            private readonly int code;
            private readonly string body;
            public Reply(int status,string text){code=status;body=text;}
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancel)
            {
                return Task.FromResult(new HttpResponseMessage((HttpStatusCode)code){Content=new StringContent(body)});
            }
        }

        private static async Task ReleaseChecks(string directory,StringBuilder report)
        {
            var store=new Store(Path.Combine(directory,"release-"+Guid.NewGuid().ToString("N")));
            string draftPath=store.FileAt("notes.txt");
            File.WriteAllText(draftPath,"Заметка 1",Encoding.GetEncoding(1251));
            Assert(NaroWindow.ReadEditorFile(draftPath)=="Заметка 1","Russian Windows-1251 import",report);
            File.WriteAllText(draftPath,"Тест ✓",new UTF8Encoding(false));
            Assert(NaroWindow.ReadEditorFile(draftPath)=="Тест ✓","UTF-8 import",report);
            File.WriteAllBytes(draftPath,new byte[]{0,0,1});
            bool binary=false;
            try{NaroWindow.ReadEditorFile(draftPath);}catch(IOException){binary=true;}
            Assert(binary,"Reject binary document in editor",report);
            report.AppendLine(VoiceRecorder.SupportsDictation()?"PASS  Input device supports PCM 16 kHz (format query only)":"LIMIT  PCM input unavailable");
            var state=new Workspace{Draft="резервная копия"};
            store.Write("workspace.json",state);
            state.Draft="черновик";
            store.Write("workspace.json",state);
            File.WriteAllText(store.FileAt("workspace.json"),"{\"Notes\":null}");
            var recovered=store.Read<Workspace>("workspace.json");
            Assert(store.Recovered && recovered.Draft=="резервная копия","Recover invalid workspace using backup",report);
            store.Write("workspace.json",recovered);
            Assert(store.Read<Workspace>("workspace.json.bak").Draft==recovered.Draft &&
                Directory.GetFiles(store.Root,"*.damaged-*").Length==1,"Repair preserves damaged source and valid backup",report);
            var shelf=new FileShelf(store);
            bool refused=false;
            try{shelf.PathOf(new ShelfItem{Id=Guid.NewGuid().ToString("N"),Name=".."});}catch(IOException){refused=true;}
            Assert(refused,"Reject invalid shelf entries",report);
            var history=new ClipboardHistory(store);
            var preferences=new Settings{HistoryLimit=10};
            Func<string,bool> add=value=>history.Record(new DataObject(DataFormats.UnicodeText,value),preferences);
            add("pinned");history.Entries[0].Pinned=true;
            for(int i=1;i<=16;i++)add(i.ToString());
            add("pinned");
            Assert(history.Entries.Count==11 && history.Entries[0].Pinned,"History pruning, duplicate items and pin retention",report);
            history.Clear();
            Assert(!File.Exists(store.FileAt("clipboard.json.bak")) && new ClipboardHistory(store).Entries.Count==0,"Clear also removes history backup",report);
            Uri link;
            Assert(!NaroWindow.WebLink("file:///C:/test.txt",out link) && !NaroWindow.WebLink("http://a:b@example.invalid",out link) &&
                NaroWindow.WebLink("https://example.invalid/path",out link),"QR link validation",report);
            Assert(!PreferencesWindow.SameService("https://example.invalid","https://other.invalid") &&
                !PreferencesWindow.SameService("https://example.invalid","https://example.invalid:7777") &&
                PreferencesWindow.SameService("https://example.invalid/v1","https://example.invalid/v2"),"Transcription key origin guard",report);
            if(preferences.ReadKey()==""){
                try{preferences.SetKey("synthetic-key");}catch(System.Security.Cryptography.CryptographicException){}
            }
            if(preferences.ReadKey()!=""){
                preferences.ApiBase="https://example.invalid/v1";
                string voice=store.FileAt("test.wav");
                File.WriteAllBytes(voice,Chirp.Synthesize(2));
                foreach(var code in new[]{401,429,503,200}){
                    bool handled=false;
                    using(var service=new NetworkServices(new Reply(code,"null"))){
                        try{await service.Transcribe(voice,preferences);}
                        catch(InvalidOperationException ex){handled=ex.Message.Contains(code.ToString()) && !ex.Message.Contains("synthetic-key");}
                        catch(InvalidDataException){handled=code==200;}
                    }
                    Assert(handled,"Mock transcription error "+code+(code==200?" with invalid body":""),report);
                }
            }
            using(var service=new NetworkServices(new Reply(200,"{}"))){
                bool handled=false;
                try{await service.Weather("sample");}catch(InvalidOperationException){handled=true;}
                Assert(handled,"Weather with empty geocoder response",report);
                handled=false;
                try{await service.Speed(10,10);}catch(IOException){handled=true;}
                Assert(handled,"Reject truncated speed sample",report);
            }
            var restart=Platform.PowerCommand("restart");
            var shutdown=Platform.PowerCommand("shutdown");
            Assert(restart.Arguments=="/r /t 0" && shutdown.Arguments=="/s /t 0" &&
                Path.GetDirectoryName(restart.FileName)==Environment.SystemDirectory,"Power command construction only",report);
            bool unknown=false;
            try{Platform.PowerCommand("unknown");}catch(ArgumentException){unknown=true;}
            Assert(unknown,"No implicit shutdown for unknown actions",report);
            Assert(NaroWindow.VisibleAccent(Colors.Black).G>=147 && NaroWindow.VisibleAccent(Colors.Lavender)==Colors.Lavender,
                "Dark accent correction and light swatch preservation",report);
            var fileNames=new[]{@"C:\Test\Обзор за январь.txt",@"C:\Test\Отчёт за январь.pdf",@"C:\Test\Резюме.docx"};
            Assert(FileSearch.Sorted(fileNames,"январь отчет").Length==1 && FileSearch.Sorted(fileNames,"*.pdf").Length==1,
                "Search across words, wildcard and extension",report);
            var roots=new[]{store.Root};
            bool canceled=false;
            try{FileSearch.Walk(roots,"x",new CancellationToken(true));}catch(OperationCanceledException){canceled=true;}
            Assert(canceled,"Cancel folder scan",report);
        }
    }

    internal sealed partial class NaroWindow
    {
        internal async Task CheckInteractions(string directory,StringBuilder report){
            settings.Animate=true;
            Navigate("home",null);UpdateLayout();
            cat.StopMotion();
            string normal=Path.Combine(directory,"avatar.png");
            WriteUi(normal,maxHeight:60);
            foreach(int dpi in new[]{96,120,144}){
                string screen=Path.Combine(directory,"home-"+dpi+".png");
                WriteUi(screen,dpi:dpi);
                using(var bitmap=new System.Drawing.Bitmap(screen))
                    SelfTest.Assert(bitmap.Width==(int)Math.Ceiling(ActualWidth*dpi/96.0) &&
                        bitmap.GetPixel(bitmap.Width/2,10*dpi/96).B>120 && bitmap.GetPixel(155*dpi/96,8*dpi/96).ToArgb()==unchecked((int)0xff000000),"WPF rendered avatar and black header at DPI "+dpi,report);
            }
            foreach(var pair in new[]{new[]{0,225},new[]{1,650},new[]{2,740},new[]{3,225},new[]{4,465},new[]{5,100},new[]{6,310}}){
                cat.StopMotion();
                if(pair[0]==6)cat.LookAt(new Point(700,300));else cat.Gesture(pair[0]);
                await Task.Delay(pair[1]);
                string frame=Path.Combine(directory,"avatar-"+pair[0]+".png");
                WriteUi(frame,maxHeight:60);
                SelfTest.Assert(!File.ReadAllBytes(normal).SequenceEqual(File.ReadAllBytes(frame)),"Avatar motion "+pair[0],report);
            }
            cat.StopMotion();settings.Animate=false;
            Activate();
            settingsButton.Focus();
            var next=new System.Windows.Input.TraversalRequest(System.Windows.Input.FocusNavigationDirection.Next);
            var prev=new System.Windows.Input.TraversalRequest(System.Windows.Input.FocusNavigationDirection.Previous);
            bool forward=settingsButton.MoveFocus(next);
            var dest=System.Windows.Input.Keyboard.FocusedElement as UIElement;
            SelfTest.Assert(forward && dest!=null && dest!=settingsButton && dest.MoveFocus(prev) && settingsButton.IsKeyboardFocused,"Tab and Shift+Tab navigation",report);
            var elevatedMeter = FrameMeter.LaunchOptions(Guid.NewGuid().ToString("N"), true);
            var ordinaryMeter = FrameMeter.LaunchOptions(Guid.NewGuid().ToString("N"), false);
            SelfTest.Assert(elevatedMeter.UseShellExecute && elevatedMeter.Verb == "runas" &&
                Path.GetFileName(elevatedMeter.FileName) == "NaroMeter.exe" && !ordinaryMeter.UseShellExecute &&
                !tray.ContextMenuStrip.Items.Cast<System.Windows.Forms.ToolStripItem>().Any(item => item.Text == L.T("allow.fps.tracking")),
                "FPS requests Windows elevation from the monitoring action, with no separate tray item", report);
            var testHud=new HudWindow(new Settings{PingHost="127.0.0.1",HudGame=false,CsTelemetry=false});
            testHud.Show();
            try{
                long before=Platform.DesktopFrames();
                using(var hw=new Hardware()){
                    hw.Read();testHud.Update(new double[]{-1,-1,-1});
                    await Task.Delay(1100);
                    var sample=hw.Read();testHud.Update(sample);
                    testHud.UpdateLayout();
                    WriteUi(Path.Combine(directory,"hud.png"),(FrameworkElement)testHud.Content);
                    SelfTest.Assert(before>=0 && Platform.DesktopFrames()>=before,"DWM timing counter",report);
                    SelfTest.Assert(GameStats.Parse("Avg: 140 fps Ping: 78")[1]==78,"Telemetry parser",report);
                    var pos=testHud.PointToScreen(new Point(12,12));
                    SelfTest.Assert(WindowFromPoint(new System.Drawing.Point((int)pos.X,(int)pos.Y))!=new System.Windows.Interop.WindowInteropHelper(testHud).Handle,"HUD click-through",report);
                }
            }finally{testHud.Close();}
            int width=settings.Width,zoom=settings.Zoom;
            foreach(var pair in new[]{new[]{440,65},new[]{440,100},new[]{566,125},new[]{800,145}}){
                settings.Width=pair[0];settings.Zoom=pair[1];Reposition();
                Navigate("home",null);UpdateLayout();
                var right=headerActions.TranslatePoint(new Point(),cat);
                SelfTest.Assert(right.X>=cat.ActualWidth/2+32 && headerActions.ActualWidth>0 &&
                    trackInfo.Visibility==Visibility.Collapsed && master.ActualWidth>=40,"Header and timeline fit at "+pair[0]+" / "+pair[1]+"%",report);
                if(pair[0]==800)WriteUi(Path.Combine(directory,"wide.png"),backdrop:Brushes.WhiteSmoke);
                if(pair[1]==100)WriteUi(Path.Combine(directory,"narrow.png"),backdrop:Brushes.WhiteSmoke);
                Navigate("work","time");UpdateLayout();
                if(pair[1]==100)WriteUi(Path.Combine(directory,"narrow-time.png"),backdrop:Brushes.WhiteSmoke);
            }
            settings.Width=width;settings.Zoom=zoom;Reposition();
            Navigate("work","time");UpdateLayout();
            Action<Button> press=b=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var h=FindUi<ComboBox>(content,"Часы таймера");
            var m=FindUi<ComboBox>(content,"Минуты таймера");
            h.SelectedIndex=24;
            SelfTest.Assert(m.SelectedIndex==0 && !m.IsEnabled && timerLabel.Text=="24:00:00","24 hour timer boundary",report);
            h.SelectedIndex=0;
            m.SelectedIndex=5;
            SelfTest.Assert(m.IsEnabled && timerLabel.Text=="05:00","Timer picker re-enables after maximum",report);
            press(FindUi<Button>(content,"Календарь"));
            await Task.Delay(100);
            var popup=FindUi<Popup>(content,"");
            SelfTest.Assert(popup!=null && popup.IsOpen && dialogDepth>0,"Reminder calendar opens",report);
            press(FindUi<Button>(popup.Child,"Следующий месяц"));
            press(FindUi<Button>(popup.Child,"14"));
            await Task.Delay(120);
            var picked=FindUi<TextBox>(content,"Дата и время");
            SelfTest.Assert(!popup.IsOpen && dialogDepth==0 && picked.Text.StartsWith("14."+DateTime.Today.AddMonths(1).ToString("MM.yyyy")),
                "Select date across months and close calendar",report);
            reminderDateInput=timerInput=null;
            Navigate("home",null);
            var command=new TaskCompletionSource<bool>();
            duration=150;position=20;isPlaying=false;rate=1;
            var playback=SendTransport(0,old=>command.Task);
            SelfTest.Assert(isPlaying && ((TextBlock)transport.Content).Text=="\uE769","Instant playback feedback before mock completion",report);
            bool duplicate=false;
            await SendTransport(0,old=>{duplicate=true;return Task.FromResult(true);});
            command.SetResult(true);await playback;
            SelfTest.Assert(isPlaying && !duplicate,"Prevent competing transport commands",report);
            await SendTransport(0,old=>Task.FromResult(false));
            SelfTest.Assert(isPlaying && !sending,"Rollback rejected pause",report);
            await SendTransport(0,old=>Task.FromResult(old));
            SelfTest.Assert(!isPlaying,"Mock pause accepted",report);
            long last=0;int calls=0;
            Func<long,Task<bool>> seek=t=>{last=t;calls++;return Task.FromResult(true);};
            startSeconds=2;
            await Task.WhenAll(RequestSeek(15,seek),RequestSeek(99,seek));
            SelfTest.Assert(calls==1 && last==TimeSpan.FromSeconds(101).Ticks,"Only newest seek sent with track offset",report);
            await RequestSeek(200,t=>Task.FromResult(false));
            SelfTest.Assert(position==99,"Rollback failed seek",report);
            startSeconds=0;ResetMedia();PaintMedia();SetStatus("");
            SelfTest.Assert(!timeline.IsEnabled && !transport.IsEnabled && !heart.IsEnabled,"No active player disables controls",report);
            SelfTest.Assert(MusicClient("Spotify.exe")=="Spotify" && MusicClient("YandexMusic")!="" && MusicClient("firefox.exe")=="","Identify supported desktop clients",report);
            var active=new Platform.VpnProfile{Name="Work",Status="Connected"};
            var oldProfiles=profiles;string vpn=settings.Vpn;
            profiles=new[]{new Platform.VpnProfile{Name="Other"},active};
            settings.Vpn="";
            SelfTest.Assert(PreferredVpn()==active,"Auto-select connected VPN profile",report);
            settings.Vpn="Missing";
            SelfTest.Assert(PreferredVpn()==null,"Do not toggle a different VPN when profile is missing",report);
            settings.Vpn=vpn;profiles=oldProfiles;
            bool connected=false;int toggles=0;
            Func<Task<bool>> read=()=>Task.FromResult(connected);
            Func<Task> toggle=async()=>{toggles++;await Task.Delay(20);connected=!connected;};
            var first=ChangeHapp(read,toggle,1);
            await ChangeHapp(read,toggle,1);await first;
            SelfTest.Assert(toggles==1 && vpnUp && !vpnToggling && pendingNotices.Count==0,"Mock Happ double-click and quiet connection",report);
            await ChangeHapp(read,toggle,1);
            SelfTest.Assert(!vpnUp && !vpnToggling && toggles==2,"Mock Happ disconnect clears spinner",report);
            await ChangeHapp(read,()=>Task.FromResult(0),1);
            SelfTest.Assert(!vpnUp && !vpnToggling && status.Text.Contains("подтвердил"),"Mock Happ timeout keeps observed status",report);
            bool unsafeLevel=false;
            try{DisplaySettings.Brightness(handle,-1);}catch(ArgumentOutOfRangeException){unsafeLevel=true;}
            SelfTest.Assert(unsafeLevel,"Invalid brightness blocked before hardware access",report);
            var oldDesktop=settings.PanelScreen;
            settings.PanelScreen="NaroMissingDisplay";
            Reposition();UpdateLayout();
            SelfTest.Assert(ActualWidth>0 && ActualHeight>0 && IsVisible,"Recover when configured display is unavailable",report);
            settings.PanelScreen=oldDesktop;
            Reposition();
            SelfTest.Assert(trayIcon.Width==System.Windows.Forms.SystemInformation.SmallIconSize.Width && Icon!=null,"Embedded app and tray icons",report);
            var backup=store.FileAt("workspace.json.tmp");
            using(var blocked=new FileStream(backup,FileMode.Create,FileAccess.Write,FileShare.None)){
                Changed();SaveWorkspace();
                SelfTest.Assert(dirty,"Locked save target preserves unsaved state",report);
            }
            SaveWorkspace();SetStatus("");
            SelfTest.Assert(!dirty,"Retry after file lock clears",report);
            Collapse(false);
        }
    }
}
