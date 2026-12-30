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
using Forms = System.Windows.Forms;

namespace Naro
{
    internal static partial class SelfTest
    {
        private sealed class Reply : HttpMessageHandler
        {
            private readonly int code;
            private readonly string body;
            public Reply(int status,string text){code=status;body=text;}
            public Uri RequestUri { get; private set; }
            public bool SentAuthorization { get; private set; }
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancel)
            {
                RequestUri = request.RequestUri;
                SentAuthorization = request.Headers.Authorization != null;
                return Task.FromResult(new HttpResponseMessage((HttpStatusCode)code){Content=new StringContent(body)});
            }
        }

        private static async Task ReleaseChecks(string directory,StringBuilder report)
        {
            var store=new Store(Path.Combine(directory,"release-"+Guid.NewGuid().ToString("N")));
            var legacy=new Settings{Output=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)};
            var oldPath=legacy.Output;
            legacy.UpgradeCaptureFolders();
            Assert(legacy.Output==oldPath && legacy.ShotFolder==Store.MediaFolder(new Settings()),"Legacy desktop screenshots move to default Naro folder",report);
            legacy.ShotFolder="";
            legacy.UpgradeCaptureFolders();
            Assert(legacy.ShotFolder=="","Explicit screenshot reset inherits common folder",report);
            var saved=new Settings{Output=Path.Combine(store.Root,"Наро"),VideoFolder=Path.Combine(store.Root,"Видео 1"),
                RecorderFolder=Path.Combine(store.Root,"Диктофон"),ShotFolder=Path.Combine(store.Root,"Снимки"),DictationFolder=Path.Combine(store.Root,"Диктовка")};
            Assert(Store.MediaFolder(new Settings())==Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),"Naro") &&
                Store.MediaFolder(saved,"")==saved.Output,"Single default and legacy output folder",report);
            foreach(string specific in new[]{saved.VideoFolder,saved.RecorderFolder,saved.ShotFolder,saved.DictationFolder}){
                string file=store.MediaPath(saved,"test",".tmp",specific);
                Assert(Path.GetDirectoryName(file)==specific && Directory.Exists(specific),"Custom destination "+Path.GetFileName(specific),report);
            }
            foreach(string text in new[]{"https://example.org/a?q=1","Привет, мир! Ёжик"}){
                using(var bitmap=NaroWindow.MakeQr(text))
                    Assert(Capture.ReadQr(bitmap)==text,"QR UTF-8 round trip "+text,report);
            }
            foreach(string text in new[]{" ",new string('я',1300)}){
                bool invalid=false;try{using(NaroWindow.MakeQr(text)){} }catch(ArgumentException){invalid=true;}
                Assert(invalid,"QR length guard",report);
            }
            Assert(new[]{"/цвет","/Color","/линейка","/ruler","/поверх","/top","/timer"}.Select(NaroWindow.DesktopKey)
                .SequenceEqual(new[]{"color","color","ruler","ruler","top","top",null}),"Desktop commands in both languages",report);
            var args=new[]{@"C:\Мои файлы\","тест \"в кавычках\"","", "a\\\"b", "Ёж"};
            var executable=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"NaroImage.exe");
            string echoed=await Task.Run(()=>MediaProcess.Run(executable,CancellationToken.None,new[]{"--test-arguments"}.Concat(args).ToArray()));
            Assert(echoed==string.Join("|",args),"Real process arguments with quotes, empty, Unicode, spaces and trailing slash",report);
            var api=new TranslationApi(false);
            using(var local=new TranslationApi(true).Request("Привет","ru"))
            using(var cloud=api.Request("A & B","en")){
                Assert(local.RequestUri.IsLoopback && local.Method==HttpMethod.Post && !local.RequestUri.Query.Any() &&
                    cloud.RequestUri.Host=="api.mymemory.translated.net" && cloud.RequestUri.Query.Contains("A%20%26%20B"),
                    "Translation loopback separation and escaped query",report);
            }
            bool oversized=false;
            try{using(api.Request(new string('я',251),"ru")){}}catch(ArgumentException){oversized=true;}
            Assert(oversized,"Translation UTF-8 byte limit",report);
            var longText=new string('я',249)+"🎵 test "+new string('б',580);
            var blocks=TranslationApi.Split(longText).ToArray();
            Assert(string.Concat(blocks)==longText && blocks.All(b=>Encoding.UTF8.GetByteCount(b)<=500 &&
                !char.IsHighSurrogate(b.Last())),"Lossless translation split with Cyrillic and surrogate pairs",report);
            var streams=new[]{new SpeechEngine.StreamInfo{codec_type="video",codec_name="h264"},new SpeechEngine.StreamInfo{codec_type="audio",codec_name="aac"}};
            Assert(Conversions.CanCopy(streams,"mp4") && !Conversions.CanCopy(streams,"webm") &&
                Conversions.VideoRate(1000000,10,1)==642000,"Remux compatibility and bitrate budget",report);
            Assert(QuickPreview.Message(@"C:\Мои файлы\тест.txt")==@"QuickLook.App.PipeMessages.Toggle|C:\Мои файлы\тест.txt|","QuickLook 4.6 command with spaces",report);
            foreach(string invalid in new[]{@"..\outside.txt","D:/root","dir/name:stream","./conf","con.txt",@"dir\..\file"}){
                bool pathRefused=false;
                try{QuickLookPackage.Destination(directory,invalid);}catch(InvalidDataException){pathRefused=true;}
                Assert(pathRefused,"QuickLook rejects unsafe path "+invalid,report);
            }
            foreach(var example in new[]{"36мс в кмч|129,6 км/ч","100 км/ч в м/с|27,78 м/с","32 °F в °C|0 °C","2 га в м²|20 000 м²","1,5 km to m|1 500 m",
                "2 kg to g|2 000 g","1.5 l to ml|1 500 ml","1 bar to кПа|100 кПа","1 кВт в Вт|1 000 Вт","1 kWh to kJ|3 600 kJ"}){
                string[] pair=example.Split('|');
                Assert(Measurements.ConvertText(pair[0]).Single()==pair[1],"Unit "+pair[0]+" = "+pair[1],report);
            }
            Assert(Measurements.ConvertText("1 gal to l").Length==2,"Ambiguous gallon variants",report);
            var rates=Currency.Rates.Read(Encoding.UTF8.GetBytes("<ValCurs Date='01.01.2026'><Valute><CharCode>USD</CharCode><Nominal>1</Nominal><Value>80,50</Value></Valute><Valute><CharCode>KZT</CharCode><Nominal>100</Nominal><Value>20,00</Value></Valute></ValCurs>"));
            foreach(var text in new[]{"260долларов в рубли","260$ в руб","260 доллар в рубль"})
                Assert(Currency.Parse(text).Convert(rates)=="20 930,00 RUB","Currency aliases "+text,report);
            Assert(Currency.Parse("0,5 USD to KZT").Convert(rates)=="201,25 KZT" && Currency.Parse("36мс в кмч")==null &&
                Currency.Parse("200 EUR to RUB").Convert(rates)==null,"Nominal, cross rates and missing currency",report);
            var world=Currency.Rates.ReadWorld(Encoding.UTF8.GetBytes(
                "{\"date\":\"2026-01-02\",\"usd\":{\"usd\":1,\"eur\":0.8,\"jpy\":160,\"aed\":4,\"bhd\":0.4,\"jmd\":156}}"));
            Assert(world.World && Currency.Parse("100 евро в иены").Convert(world)=="20 000,00 JPY" &&
                Currency.Parse("1 BHD to JMD").Convert(world)=="390,00 JMD" &&
                Currency.Parse("1 дирхам в ¥").Convert(world)=="40,00 JPY","Global table, non-CBR pairs and aliases",report);
            Assert(NaroWindow.TranslationIndex(0,"Hello")==1 && NaroWindow.TranslationIndex(0,"Привет")==0 && NaroWindow.TranslationIndex(1,"Hello")==0,"Automatic and fixed translation direction",report);
            Assert(!new Settings().ShowRecordingPanel && new Settings().AskTranscriptOptions && NaroWindow.TranscriptIndex(0,true)==1 &&
                NaroWindow.TranscriptIndex(0,false)==0 && NaroWindow.TranscriptIndex(3,false)==2,"Recording defaults and saved subtitle format",report);
            var candidates=new[]{"Discord.lnk","Калькулятор.lnk","Other.lnk"};
            foreach(string query in new[]{"вшысщкв","discrd","калькултор"})
                Assert(SearchRank.Candidates(candidates,query,CancellationToken.None).First()==candidates[query=="калькултор"?1:0],
                    "Layout and typo ranking "+query,report);
            Assert(SearchRank.Swap(@"C:\путь с пробелами")==@"C:\путь с пробелами" &&
                SearchRank.Swap("https://example.org")=="https://example.org" && SearchRank.Swap("/qr") == "/qr" &&
                SearchRank.Normalize("Ёж C++ ２０")=="еж c++ 20","Preserve paths, URLs, commands and significant symbols",report);
            Assert(!new Settings().RecordAudio && AudioTimeline.Frames(TimeSpan.FromMinutes(10))==28800000 &&
                AudioTimeline.Pcm(1,1,true)==32767 && AudioTimeline.Pcm(-1,-1,true)==-32767,"Silent upgrade, 10 minute sample count and mix bounds",report);
            await Task.Run(()=>AudioTimeline.TestSilence(store.FileAt("pause.wav")));
            Assert(true,"Pause excludes elapsed time, exact WAV silence",report);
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
            string localWav = store.FileAt("local-whisper.wav");
            File.WriteAllBytes(localWav, Chirp.Synthesize(2));
            preferences.ApiBase = "http://127.0.0.1:8080/inference";
            preferences.VoiceModel = "small";
            var localReply = new Reply(200, "{\"text\":\"проверка диктовки\"}");
            using (var service = new NetworkServices(localReply))
                Assert(NetworkServices.CanTranscribe(preferences) &&
                    await service.Transcribe(localWav, preferences) == "проверка диктовки" &&
                    localReply.RequestUri.AbsoluteUri == preferences.ApiBase && !localReply.SentAuthorization,
                    "Local whisper.cpp uses its inference endpoint without sending a stored cloud key", report);
            Assert(NetworkServices.TranscriptionUri("https://api.groq.com/openai/v1/audio/transcriptions").AbsoluteUri ==
                "https://api.groq.com/openai/v1/audio/transcriptions", "Full transcription endpoint is accepted", report);
            bool plaintextBlocked = false;
            try { NetworkServices.TranscriptionUri("http://example.invalid/v1"); }
            catch (ArgumentException) { plaintextBlocked = true; }
            Assert(plaintextBlocked, "Non-loopback HTTP dictation is rejected", report);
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
                "Contrast for small foreground labels only and light swatch preservation",report);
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
        private async Task CheckDictationFocus(StringBuilder report)
        {
            // Inspect the test controls directly, without stealing focus or changing the clipboard.
            using (var form = new Forms.Form())
            using (var edit = new Forms.TextBox())
            using (var secret = new Forms.TextBox { UseSystemPasswordChar = true })
            using (var button = new Forms.Button())
            {
                form.Controls.AddRange(new Forms.Control[] { edit, secret, button });
                Func<IntPtr,Task<bool>> accepts = hwnd => Task.Run(() =>
                    Platform.EditableField(System.Windows.Automation.AutomationElement.FromHandle(hwnd)));
                SelfTest.Assert(await accepts(edit.Handle), "Dictation recognizes editable text", report);
                edit.Text="abc текст def";edit.Select(4,5);
                secret.Text="test";secret.SelectAll();
                Func<IntPtr,Task<string>> selection=hwnd=>Task.Run(()=>SelectedText(System.Windows.Automation.AutomationElement.FromHandle(hwnd)));
                SelfTest.Assert(await selection(secret.Handle)==null,"Translate rejects UIA password fields",report);
                string selectedText=await selection(edit.Handle);
                if(selectedText==null)report.AppendLine("LIMIT  WinForms UIA TextPattern unavailable, manual paste required");
                else SelfTest.Assert(selectedText=="текст","Translate reads only selected text",report);
                edit.ReadOnly = true;
                SelfTest.Assert(!await accepts(edit.Handle), "Dictation skips read-only text", report);
                SelfTest.Assert(!await accepts(secret.Handle), "Dictation skips password fields", report);
                SelfTest.Assert(!await accepts(button.Handle), "Dictation skips buttons", report);
                SelfTest.Assert(!Platform.FocusedEditor(form.Handle), "Dictation rejects a background window", report);
            }
        }

        internal async Task CheckInteractions(string directory,StringBuilder report){
            settings.Animate=true;
            Navigate("home",null);UpdateLayout();
            cat.StopMotion();
            string priorSource = likeSource;
            bool? priorLike = trackLiked;
            likeSource = "Яндекс Музыка";
            trackLiked = true;
            PaintHeart();
            bool filled = ((System.Windows.Shapes.Path)heart.Content).Fill == Ui.Brush("Accent");
            trackLiked = false;
            PaintHeart();
            SelfTest.Assert(filled && ((System.Windows.Shapes.Path)heart.Content).Fill == Brushes.Transparent,
                "Yandex heart reflects confirmed liked and unliked states", report);
            likeSource = priorSource;
            trackLiked = priorLike;
            PaintHeart();
            int modalBefore = dialogDepth;
            foreach (var flow in new[] { NAudio.CoreAudioApi.DataFlow.Render, NAudio.CoreAudioApi.DataFlow.Capture })
            {
                var button = flow == NAudio.CoreAudioApi.DataFlow.Render ? speakerKey : micKey;
                var menu = button.ContextMenu;
                var opened=new TaskCompletionSource<bool>();
                RoutedEventHandler onOpen=(s,e)=>opened.TrySetResult(true);
                menu.Opened+=onOpen;
                try{
                    ChooseAudio(flow);
                    await Task.WhenAny(opened.Task,Task.Delay(2000));
                }finally{menu.Opened-=onOpen;}
                SelfTest.Assert(menu.IsOpen && menu.PlacementTarget == button && menu.Items.Count >= 2 &&
                    dialogDepth == modalBefore + 1, "Audio device menu opens on " + flow + " button (visible="+button.IsVisible+", open="+menu.IsOpen+", count="+menu.Items.Count+", depth="+dialogDepth+"/"+modalBefore+")", report);
                menu.IsOpen = false;
                for (int attempt = 0; attempt < 15 && dialogDepth != modalBefore; attempt++)
                    await Task.Delay(40);
                SelfTest.Assert(dialogDepth == modalBefore, "Closing audio device menu restores panel interaction for " + flow, report);
            }
            var hit=new float[]{.12f,0,0,0,.001f,0,0,0,0,.008f};
            double lastPeak=0;
            foreach(int hz in new[]{60,144}){
                var envelope=new PulseEnvelope();
                envelope.Step(hit,1.0/hz);
                double initialPulse=envelope.Level(0);
                for(int i=1;i<(int)(hz*.06);i++)envelope.Step(null,1.0/hz);
                double peak=envelope.Level(0);
                for(int i=0;i<hz/5;i++)envelope.Step(null,1.0/hz);
                double tail=envelope.Level(0);
                for(int i=0;i<2*hz;i++)envelope.Step(null,1.0/hz);
                SelfTest.Assert(initialPulse<50 && peak>75 && peak<120 && tail>10 && tail<peak*.6 &&
                    envelope.Level(0)==0 && (lastPeak==0 || Math.Abs(peak-lastPeak)<12),
                    "Smooth pulse, packet hold and release at "+hz+" Hz",report);
                lastPeak=peak;
            }
            bool spectrumSetting=settings.ShowSpectrum;
            try{
                settings.ShowSpectrum=true;
                UpdateSpectrum();
                if(spectrum!=null){
                    for(int i=0;i<5;i++){await Task.Delay(85);UpdateSpectrum();}
                    UpdateLayout();
                    SelfTest.Assert(soundTint.IsVisible && soundTint.ActualWidth>=playerCard.ActualWidth-4,"WASAPI visualizer shown without a media session",report);
                    soundPulse.Reset();soundPulse.Step(hit,.016);soundPulse.Step(null,.04);PaintSound();
                    SelfTest.Assert(((Color)((LinearGradientBrush)soundTint.Background).GradientStops[0].GetAnimationBaseValue(GradientStop.ColorProperty)).A>70,"Bass changes the player background",report);
                    WriteUi(Path.Combine(directory,"spectrum.png"));
                }else report.AppendLine("SKIP  No compatible loopback device for visualizer");
                settings.ShowSpectrum=false;UpdateSpectrum();
                SelfTest.Assert(spectrum==null && !soundTint.IsVisible,"Visualizer releases audio when disabled",report);
            }finally{settings.ShowSpectrum=spectrumSetting;StopSpectrum();}
            string normal=Path.Combine(directory,"avatar.png");
            WriteUi(normal,maxHeight:60);
            foreach(int dpi in new[]{96,120,144,192}){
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
            await CheckDictationFocus(report);
            var elevatedMeter = FrameMeter.LaunchOptions(Guid.NewGuid().ToString("N"), true);
            var ordinaryMeter = FrameMeter.LaunchOptions(Guid.NewGuid().ToString("N"), false);
            SelfTest.Assert(elevatedMeter.UseShellExecute && elevatedMeter.Verb == "runas" &&
                Path.GetFileName(elevatedMeter.FileName) == "NaroMeter.exe" && !ordinaryMeter.UseShellExecute &&
                !tray.ContextMenuStrip.Items.Cast<System.Windows.Forms.ToolStripItem>().Any(item => item.Text == L.T("allow.fps.tracking")),
                "FPS requests Windows elevation from the monitoring action, with no separate tray item", report);
            var oldSettings=new Settings{HudSize=16,HudRow=true,HudMask=21};
            var layout=HudLayout.General(oldSettings);
            layout.Order="42403";
            SelfTest.Assert(layout.Indices().SequenceEqual(new[]{4,2,0}) && layout.Row && layout.Size==16 && layout.Inset==12,"HUD legacy layout and custom order",report);
            oldSettings.AppLayouts=new System.Collections.Generic.Dictionary<string,HudLayout>{
                {"demo.exe",new HudLayout{Size=12,Mask=3,Corner=3,Opacity=62}}};
            SelfTest.Assert(HudLayout.Resolve(oldSettings,layout,"Demo").Mask==3 && HudLayout.Resolve(oldSettings,layout,"notepad")==layout &&
                HudLayout.Resolve(oldSettings,layout,null)==layout,"Application layout switches back to global",report);
            SelfTest.Assert(HudSensors.Read(new string[0]).Count==0,"No sensors requested",report);
            using(var disabled=new Hardware())SelfTest.Assert(disabled.Read(0).All(n=>n<0),"Disabled hardware counters remain unavailable",report);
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
            var savedQuiet = settings.Quiet;
            settings.Quiet = true;
            var first=ChangeHapp(read,toggle,1);
            await ChangeHapp(read,toggle,1);await first;
            SelfTest.Assert(toggles==1 && vpnUp && !vpnToggling && pendingNotices.Count==0,"Mock Happ double-click and quiet connection",report);
            await ChangeHapp(read,toggle,1);
            SelfTest.Assert(!vpnUp && !vpnToggling && toggles==2,"Mock Happ disconnect clears spinner",report);
            await ChangeHapp(read,()=>Task.FromResult(0),1);
            SelfTest.Assert(!vpnUp && !vpnToggling && status.Text.Contains("подтвердил"),"Mock Happ timeout keeps observed status",report);
            settings.Quiet = false;
            ObserveVpn("Happ",true);
            ObserveVpn("Happ",true);
            observedVpnCountry = "NL";
            SetVpnState(false,null,L.T("vpn.status.unavailable"));
            ObserveVpn("Happ",false);
            SelfTest.Assert(pendingNotices.Count==2 &&
                pendingNotices.Peek().Kind=="vpn.notice.connected" &&
                pendingNotices.Last().Kind=="vpn.notice.disconnected" &&
                pendingNotices.Last().Text=="Happ · "+new System.Globalization.RegionInfo("NL").DisplayName,
                "VPN notices use confirmed transitions, preserve last region and skip repeated or unavailable status",report);
            pendingNotices.Clear();
            settings.Quiet = savedQuiet;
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
