using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Threading.Tasks;
using System.Windows.Media;
using NAudio.CoreAudioApi;
using Forms=System.Windows.Forms;

namespace Naro {
    internal sealed partial class NaroWindow {
        internal async Task FeatureChecks(string directory,StringBuilder report){
            Action<bool,string> check=(ok,message)=>SelfTest.Assert(ok,message,report);
            settings.Animate=false;settings.Quiet=false;settings.Telemetry=true;settings.HideRest=false;
            pendingNotices.Clear();if(activeNotice!=null){DismissNotice();AdvanceNotices(DateTime.Now);}
            Expand(false);Navigate("home",null);UpdateLayout();
            var screen=new System.Drawing.Rectangle(-1920,0,1920,1080);
            var part=new System.Drawing.Rectangle(-150,10,110,30);
            check(PingZone.From(part,screen).Map(screen)==part && PingZone.Parse("Ping: 67 ms")==67 &&
                  PingZone.Parse("82 мс")==82 && PingZone.Parse("FPS 60  Ping 77")==-1,"Custom ping region mapping, second screen and ambiguous labels");
            settings.PingZones["sample"]=PingZone.From(part,screen);
            store.Write("ping-test.json",settings);
            check(store.Read<Settings>("ping-test.json").PingZones["sample"].Map(screen)==part,"Game ping area persists");
            settings.PingZones.Clear();
            var savedColor=settings.Accent;
            var oldIcon=trayIcon;
            settings.Accent="#84E7E1";SetAccent();Render();UpdateLayout();
            var captionBrushes = new[] { "shot", "video", "power", "bt", "time", "clipboard", "ocr" }
                .SelectMany(key => ((Canvas)((Viewbox)Ui.Caption(key, key).Children[0]).Child)
                    .Children.OfType<System.Windows.Shapes.Path>())
                .Select(path => (SolidColorBrush)(path.Fill ?? path.Stroke)).ToArray();
            var initialTone = captionBrushes[0].Color;
            check(captionBrushes.All(brush => brush == Ui.Brush("KeyInk")),
                "Capture, workspace and system captions share the Naro action icon color");
            check(tray.Icon!=oldIcon && ((SolidColorBrush)Ui.Brush("KeyInk")).Color.G>((SolidColorBrush)Ui.Brush("KeyInk")).Color.R,
                "Accent refreshes tray and Overview");
            settings.Accent="#2748AF";SetAccent();Render();UpdateLayout();
            check(captionBrushes.All(brush => brush.Color != initialTone && brush.Color.B > brush.Color.R),
                "Existing caption icons follow a new Naro accent");
            check(((SolidColorBrush)Ui.Brush("Accent")).Color==Color.FromRgb(39,72,175) && ((SolidColorBrush)Ui.Brush("OnAccent")).Color==Colors.White,
                "Preserve exact dark HEX with separate contrast for foreground");
            check(ColorField.Hsv(0,1,1)==Colors.Red && ColorField.Hsv(120,1,1)==Colors.Lime && ColorField.Hsv(240,1,1)==Colors.Blue
                && ColorField.Hsv(360,0,1)==Colors.White && ColorField.Hsv(0,0,0)==Colors.Black,"HSV field primaries and extremes");
            check(Platform.LikedLabel("Нравится",8)==true && Platform.LikedLabel("Нравится",0)==false &&
                  Platform.LikedLabel("Не нравится",0)==null && Platform.LikedLabel("Remove from Liked Songs",0)==true &&
                  Platform.LikedLabel("Save to Liked Songs",0)==false,"Music labels, toggle state and dislike exclusion");
            var picture=store.FileAt("sample-background.png");
            using(var canvas=new System.Drawing.Bitmap(80,40)){
                using(var graphics=System.Drawing.Graphics.FromImage(canvas)){
                    graphics.Clear(System.Drawing.Color.OrangeRed);
                    graphics.FillRectangle(System.Drawing.Brushes.Blue,60,0,20,40);
                }
                var section=ReadPhoto(EncodeCrop(canvas,.75,0,.25,1,240));
                var testTone=ArtworkColor((System.Windows.Media.Imaging.BitmapSource)((ImageBrush)section).ImageSource);
                check(testTone.Value.B>testTone.Value.R,"Clock crop samples only the selected source region");
                canvas.Save(picture,System.Drawing.Imaging.ImageFormat.Png);
            }
            var storedImage=PreparePhoto(picture);
            var custom=ReadPhoto(storedImage) as ImageBrush;
            var sample=ArtworkColor((System.Windows.Media.Imaging.BitmapSource)custom.ImageSource);
            check(sample.Value.R>sample.Value.B && ReadPhoto("invalid")==null,
                "Clock photo roundtrip, invalid photo fallback and album tint independent of theme");
            var manualBrush = (SolidColorBrush)Ui.Brush("Accent");
            var playingBefore = isPlaying;
            var previousColor = albumColor;
            settings.FollowArtwork = true;
            isPlaying = true;
            albumColor = sample;
            SyncArtworkTheme();
            check(captionBrushes.All(brush => brush.Color.R > brush.Color.B),
                "Existing caption icons follow the track artwork");
            check(manualBrush.Color == VisibleAccent(sample.Value) && settings.Accent == "#2748AF",
                "Album accent updates existing views and preserves the manual HEX");
            isPlaying = false;
            SyncArtworkTheme();
            check(manualBrush.Color == Color.FromRgb(39,72,175),"Pause restores manual color");
            isPlaying = true;
            albumColor = null;
            SyncArtworkTheme();
            check(manualBrush.Color == Color.FromRgb(39,72,175),"Missing artwork uses manual color");
            settings.FollowArtwork = false;
            albumColor = previousColor;
            isPlaying = playingBefore;
            settings.Accent=savedColor;SetAccent();Render();UpdateLayout();
            check(hudKey.IsVisible && speakerKey.IsVisible && micKey.IsVisible,"Overview buttons");
            check(BatteryValue(Forms.BatteryChargeStatus.NoSystemBattery,1)==-1 && BatteryValue(Forms.BatteryChargeStatus.Unknown,0)==-1 &&
                BatteryValue(Forms.BatteryChargeStatus.High,.79f)==79 && BatteryValue(Forms.BatteryChargeStatus.Charging,0)==0,"Battery missing, unknown, charged and empty");
            check((battery.Visibility==Visibility.Visible)==(ReadBattery()>=0),"Battery visibility matches Windows");
            PaintBattery(68);
            PaintAudio(speakerKey,DataFlow.Render,true);PaintAudio(micKey,DataFlow.Capture,true);
            UpdateLayout();WriteUi(Path.Combine(directory,"battery.png"),backdrop:Brushes.WhiteSmoke);
            check(Math.Abs(charge.Width-11.56)<.01 && percent.Text=="68%" && ((Grid)micKey.Content).Children.Count==2 && ((Grid)speakerKey.Content).Children.Count==2,"Simulated battery fill and muted icons");
            foreach(var flow in new[]{DataFlow.Render,DataFlow.Capture}){
                try{
                    bool state=AudioMute(flow,null,false);
                    check(state==AudioMute(flow,state,false),"Core Audio "+flow+" set existing mute value without changing it");
                }catch(System.Runtime.InteropServices.COMException){report.AppendLine("LIMIT  Audio mute "+flow);}
            }
            Navigate("system","controls");
            var oldBt=bluetooth;var oldVpn=vpnState;var oldKey=vpnFingerprint;var oldUp=vpnUp;
            bluetooth=BluetoothState.On;SetVpnState(true,"sample","VPN");RefreshLabels();UpdateLayout();
            check((string)vpnSwitch.Content=="Выключить VPN" && (string)radioSwitch.Content=="Выключить Bluetooth" && hudKey.IsVisible,"Connected switch labels and system HUD");
            WriteUi(Path.Combine(directory,"switches.png"));
            int originalWidth=settings.Width;
            settings.Width=440;Reposition();UpdateLayout();WriteUi(Path.Combine(directory,"switches-small.png"));
            settings.Width=originalWidth;Reposition();
            bluetooth=BluetoothState.Off;SetVpnState(false,"","VPN");RefreshLabels();
            check(vpnBadge.Visibility==Visibility.Collapsed,"Hide VPN badge with no running client or tunnel");
            vpnClientRunning=true;UpdateVpnVisibility();
            check(vpnBadge.IsVisible && !mode.IsVisible,"Running VPN client replaces idle status without moving header buttons");
            vpnClientRunning=false;UpdateVpnVisibility();
            check((string)vpnSwitch.Content=="Включить VPN" && (string)radioSwitch.Content=="Включить Bluetooth","Disconnected switch labels");
            bluetooth=oldBt;SetVpnState(oldUp,oldKey,oldVpn);
            foreach(int period in new[]{1,60,1440,10080}){
                var r=new Reminder{DueUtc=DateTime.UtcNow.Ticks,RepeatMinutes=period};long tick=r.DueUtc;
                long step=TimeSpan.FromMinutes(period).Ticks;
                check(r.Advance(tick+step*4+10) && r.DueUtc==tick+step*5 && !r.Advance(tick),"Skip missed intervals without drift "+period);
            }
            Navigate("work","time");
            FindUi<ComboBox>(content,"Единица повтора").SelectedIndex=2;
            FindUi<TextBox>(content,"Интервал повтора").Text="3";
            FindUi<TextBox>(content,"Текст напоминания").Text="Перерыв";
            Navigate("home",null);Navigate("work","time");UpdateLayout();
            WriteUi(Path.Combine(directory,"repeat.png"));
            FindUi<Button>(content,"Добавить").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var recurring=data.Reminders.Single(r=>r.Text=="Перерыв");
            check(recurring.RepeatMinutes==180 && store.Read<Workspace>("workspace.json").Reminders.Any(r=>r.RepeatMinutes==180),"Create repeating reminder after navigation, persist");
            recurring.DueUtc=DateTime.UtcNow.AddMinutes(-181).Ticks;
            Tick();Tick();
            check(data.Reminders.Contains(recurring) && recurring.DueUtc>DateTime.UtcNow.AddMinutes(178).Ticks &&
                pendingNotices.Count(n=>n.Alarm && n.Text=="Перерыв")==1,"Due recurring reminder fires once and advances");
            pendingNotices.Clear();
            data.Reminders.Remove(recurring);Changed();SaveWorkspace();
            check(QuickQuery.Calculate("2490*0,85")=="2116,5" && QuickQuery.Calculate("(25+5)×3/2")=="45" &&
                QuickQuery.Calculate("100*15%")=="15" && QuickQuery.Calculate("1/0")=="Деление на ноль","Decimal calculator, precedence, percent, divide by zero");
            check(QuickQuery.Calculate("2 ч 45 мин в мин")=="165 мин" && QuickQuery.Calculate("2ч45мин в минуты")=="165 мин" &&
                QuickQuery.Calculate("1.5 hours to minutes")=="90 мин","Time conversions in Russian and English");
            check(QuickQuery.Command("/таймер 25 мин")=="timer 1500" && QuickQuery.Command("/timer 1h20m")=="timer 4800" &&
                QuickQuery.Command("/т 25")=="timer 1500" && QuickQuery.Command("/таймер 25 часов")==null,"Timer aliases and maximum");
            check(QuickQuery.Command("/загрузки")=="downloads" && QuickQuery.Command("/dl")=="downloads" && Directory.Exists(DownloadsDirectory()) &&
                QuickQuery.Command("/микрофон выкл")=="mic-off" && QuickQuery.Command("/mic on")=="mic-on" &&
                QuickQuery.Command("/звук выключить")=="sound-off" && QuickQuery.Command("/unknown")==null,"Commands and Downloads location");
            testFolders=null;
            string copy=null;clipboard.WriteText=s=>copy=s;
            Action enter=()=>queryBox.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,source,0,Key.Enter){RoutedEvent=Keyboard.PreviewKeyDownEvent});
            ToggleFinder();queryBox.Text="2490*0,85";UpdateLayout();
            WriteUi(Path.Combine(directory,"calculator.png"),backdrop:Brushes.WhiteSmoke,maxHeight:210);
            enter();check(!finding && copy=="2116,5","Enter copies calculator result to isolated sink");
            ToggleFinder();queryBox.Text="36мс в кмч";enter();
            check(!finding && copy=="129,6 км/ч","Finder copies compact speed notation");
            ToggleFinder();queryBox.Text="/таймер 25 мин";enter();
            check(!finding && Math.Abs((data.TimerDueUtc-DateTime.UtcNow.Ticks)/(double)TimeSpan.TicksPerSecond-1500)<2,"Enter starts 25 minute timer");
            data.TimerDueUtc=0;timerInput=null;Changed();SaveWorkspace();
            ToggleFinder();queryBox.Text="powershell";
            for(int j=0;j<60 && matches.Items.Count==0;j++)await Task.Delay(50);
            var appPath=(string)((ListBoxItem)matches.Items[0]).Tag;
            check(appPath==Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe") && File.Exists(appPath),"PowerShell application ranks first");
            using(var launched=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(appPath,"-NoLogo -NoProfile -NonInteractive"){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true
            })){
                launched.StandardInput.Close();
                check(await Task.Run(()=>launched.WaitForExit(6000)) && launched.ExitCode==0,"Launch resolved Windows PowerShell with closed input and no profile");
            }
            UpdateLayout();WriteUi(Path.Combine(directory,"app-search.png"),backdrop:Brushes.WhiteSmoke,maxHeight:300);
            CloseFinder(false);pendingNotices.Clear();
            if(activeNotice!=null){DismissNotice();AdvanceNotices(DateTime.Now);}
            Collapse(false);
            const string reminder="Забрать заказ из мастерской и позвонить Алексею перед встречей";
            EnqueueNotice("reminder",reminder);AdvanceNotices(DateTime.Now);UpdateLayout();
            check(noticeBadge.IsVisible && noticeBadge.ActualWidth==36 && noticeText.ActualHeight>16 &&
                  noticeText.ActualHeight<=32 && (string)noticeText.ToolTip==reminder,"Reminder icon and two-line notification with full tooltip");
            WriteUi(Path.Combine(directory,"reminder.png"),backdrop:Brushes.WhiteSmoke,maxHeight:145);
            DismissNotice();AdvanceNotices(DateTime.Now);
            var qr=new ZXing.BarcodeWriter{Format=ZXing.BarcodeFormat.QR_CODE,Options=new ZXing.Common.EncodingOptions{Width=280,Height=280,Margin=3}};
            using(var bitmap=qr.Write("Naro QR 123"))captureImage=Capture.ImageFrom(bitmap);
            Tell("Скриншот","В буфере",true);AdvanceNotices(DateTime.Now);UpdateLayout();
            check(shotTools.IsVisible && !revealFile.IsVisible,"Screenshot quick actions with clipboard-only image");
            WriteUi(Path.Combine(directory,"shot-tools.png"),backdrop:Brushes.WhiteSmoke,maxHeight:145);
            Action<int> press=i=>((Button)shotTools.Children[i]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            press(1);for(int i=0;i<100 && shotBusy;i++)await Task.Delay(50);
            check(copy=="Naro QR 123","QR action reads original clipboard-only screenshot");
            press(2);for(int i=0;i<100 && shotBusy;i++)await Task.Delay(50);
            var file=data.Shelf.First();
            check(File.Exists(shelf.PathOf(file)) && !shotShelf.IsEnabled,"Screenshot to shelf, duplicate action disabled");
            check(file.Name.EndsWith(".png") && file.Name.Contains(DateTime.Today.ToString("yyyy-MM-dd")),
                "Clipboard screenshots use readable date and time on the shelf");
            DismissNotice();AdvanceNotices(DateTime.Now);
            var png=store.FileAt("ocr.png");
            using(var bmp=new System.Drawing.Bitmap(720,100))
            using(var graphics=System.Drawing.Graphics.FromImage(bmp))
            using(var font=new System.Drawing.Font("Arial",34)){
                graphics.Clear(System.Drawing.Color.White);
                graphics.DrawString("12345 67890",font,System.Drawing.Brushes.Black,12,12);
                bmp.Save(png,System.Drawing.Imaging.ImageFormat.Png);
            }
            int width=settings.Width;settings.Width=440;Reposition();
            Expand(false);Tell("Скриншот","Файл",true,png);AdvanceNotices(DateTime.Now);UpdateLayout();
            check(!noticeBadge.IsVisible && revealFile.IsVisible && shotShelf.IsVisible && noticeTitle.ActualWidth>40,"Saved screenshot controls on narrow panel");
            WriteUi(Path.Combine(directory,"shot-small.png"),backdrop:Brushes.WhiteSmoke,maxHeight:120);
            if(Capture.OcrLanguages().Length>0){
                press(0);for(int i=0;i<160 && shotBusy;i++)await Task.Delay(50);
                check(copy.Contains("12345"),"OCR action on saved screenshot");
            }
            settings.Width=width;Reposition();
            DismissNotice();AdvanceNotices(DateTime.Now);
            Collapse(false);
        }
    }
}
