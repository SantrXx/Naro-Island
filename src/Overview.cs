using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using NAudio.CoreAudioApi;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private UIElement trackInfo;
        private Panel quickTools;
        private TextBlock clockHome, song, artist, outputName, volumePercent;
        private Button transport;
        private Slider master;
        private Border cover;
        private Button previous, following;
        private bool syncingVolume;
        private MMDevice device;
        private DateTime deviceCheck;

        private static TextBlock Single(string text, int size, string tone)
        {
            var t = Ui.Text(text, size, tone, tone == "Ink");
            t.TextWrapping = TextWrapping.NoWrap;
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            return t;
        }

        private static Button Small(string icon, string label, Action click)
        {
            var b = Ui.IconButton(icon, label, click);
            b.Width = 32; b.Height = b.MinHeight = 29;
            b.Background = b.BorderBrush = Brushes.Transparent;
            b.Margin = new Thickness(0);
            ToolTipService.SetInitialShowDelay(b,700); ToolTipService.SetBetweenShowDelay(b,0);
            return b;
        }

        private static FrameworkElement OutlineIcon(string path)
        {
            return new System.Windows.Shapes.Path{
                Data=Geometry.Parse(path), Stroke=Ui.Brush("Ink"), StrokeThickness=1.4,
                StrokeLineJoin=PenLineJoin.Round, StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round,
                Width=16,Height=16, Stretch=Stretch.Uniform, VerticalAlignment=VerticalAlignment.Center
            };
        }

        private UIElement HomePage()
        {
            clockHome = Single("", 32, "Ink");
            dateLabel = Single("", 13, "Muted");
            dateLabel.Margin = new Thickness(12, 16, 0, 0);
            var quick = Ui.Tiles(2,
                Small("\uE722",L.T("ui.capture.selected.area"), async () => await RunCapture("shot",false)),
                Small("\uE714",L.T("ui.start.or.stop.screen.recording"), async () => await RunCapture("video",true)),
                Small("\uE8C1",L.T("ui.recognize.screen.text"), async () => await RunCapture("ocr",false)),
                Small("\uE720",L.T("dictation"), async () => await ToggleVoice()),
                Small("\uE8C8",L.T("clipboard.3"), () => Navigate("work","clipboard",true)),
                Small("\uE70F",L.T("notes"), () => Navigate("work","notes")),
                Small("\uE91B",L.T("ui.read.qr.code.and.open.link"), async () => await RunCapture("qr",false)),
                Small("\uE823",L.T("timer"), () => Navigate("work","time")),
                Small("\uE701",L.T("ui.connect.or.disconnect.vpn"), async () => await ChangeVpn()),
                Small("\uE702","Bluetooth", async () => await ChangeBluetooth()));
            int i = 0;
            foreach (Button b in quick.Children)
            {
                b.Width = 38; b.Height = 37;
                ((TextBlock)b.Content).SetResourceReference(TextBlock.ForegroundProperty,"Ink");
                string hint = Shortcut(new[]{"shot","video","ocr","voice","clipboard","notes","qr","time","vpn","bt"}[i++],"");
                if (hint.Length > 0) b.ToolTip += "   " + hint;
                System.Windows.Automation.AutomationProperties.SetName(b,b.ToolTip.ToString());
            }
            ((Button)quick.Children[6]).Content=OutlineIcon("M1 1H7V7H1Z M11 1H17V7H11Z M1 11H7V17H1Z M11 11H13V13H17V17H15 M11 15V17");
            ((Button)quick.Children[8]).Content=OutlineIcon("M9 1L16 4V9Q16 14 9 18Q2 14 2 9V4Z M6 9L8 11L12 7");
            quickTools=quick;
            var rail = Ui.Card(quick, 5);
            rail.BorderThickness=new Thickness(1,0,0,0);rail.Padding=new Thickness(9,0,0,0);
            rail.Margin = new Thickness(8,0,0,8);
            var top = new DockPanel();
            DockPanel.SetDock(rail,Dock.Right);
            top.Children.Add(rail);
            song = Single("", 14,"Ink");
            artist = Single("",12,"Muted");
            cover = new Border { Width=44, Height=44, CornerRadius=new CornerRadius(10), Margin=new Thickness(0,0,12,0) };
            var row = new DockPanel();
            row.Children.Add(cover);
            cover.ToolTip=L.T("ui.choose.player");
            cover.Cursor=song.Cursor=System.Windows.Input.Cursors.Hand;
            cover.MouseLeftButtonUp+=(s,e)=>ChooseSession();
            song.MouseLeftButtonUp+=(s,e)=>ChooseSession();
            transport = Small("\uE768",L.T("ui.play.or.pause"),()=>MediaCommand(0));
            previous = Small("\uE892",L.T("ui.previous.track"),()=>MediaCommand(-1));
            following = Small("\uE893",L.T("ui.next.track"),()=>MediaCommand(1));
            row.Children.Add(Ui.Stack(song,artist));
            outputName = Single("",11,"Muted");
            outputName.Margin = new Thickness(4,5,0,0);
            var audio = new DockPanel();
            var mixer = Small("\uE9E9",L.T("ui.app.volume.mixer"),()=>OpenPath(Path.Combine(Environment.SystemDirectory,"SndVol.exe")));
            var sound = speakerKey=AudioButton(DataFlow.Render);
            volumePercent = Single("",11,"Ink");
            volumePercent.VerticalAlignment = VerticalAlignment.Center;
            volumePercent.Width = 39;
            DockPanel.SetDock(mixer,Dock.Right); audio.Children.Add(mixer);
            DockPanel.SetDock(volumePercent,Dock.Right); audio.Children.Add(volumePercent);
            audio.Children.Add(sound);
            audio.Children.Add(micKey=AudioButton(DataFlow.Capture));
            outputName.Cursor=System.Windows.Input.Cursors.Hand;
            outputName.MouseLeftButtonUp+=(s,e)=>ChooseAudio(DataFlow.Render);
            master = new Slider { Maximum=100, IsMoveToPointEnabled=true, Margin=new Thickness(2,0,9,0) };
            System.Windows.Automation.AutomationProperties.SetName(master,L.T("ui.windows.volume"));
            master.ValueChanged += (s,e) => {
                if (syncingVolume || device==null || s!=master) return;
                Safe(L.T("ui.volume"),()=> {
                    device.AudioEndpointVolume.MasterVolumeLevelScalar=(float)e.NewValue/100;
                    if(e.NewValue>0) device.AudioEndpointVolume.Mute=false;
                    volumePercent.Text=Math.Round(e.NewValue)+"%";
                });
            };
            audio.Children.Add(master);
            top.Children.Add(Ui.Stack(ClockRow(), Ui.Card(Ui.Stack(trackInfo=Ui.Stack(row,TransportBar()),outputName,audio),9)));
            var page = Ui.Stack(top);
            reminderPreview = Single("",12,"Muted");
            var reminder = Ui.Card(Ui.Stack(CardTop("\uEA8F",Single(L.T("up.next"),13,"Ink"),
                Small("\uE72A",L.T("time"),()=>Navigate("work","time"))),reminderPreview),10);
            if(settings.ShowWeather){
                reminder.Margin=new Thickness(4,0,0,9);
                page.Children.Add(Ui.Tiles(2,WeatherCard(),reminder));
            } else page.Children.Add(reminder);
            if(settings.Telemetry) page.Children.Add(HardwareCard());
            page.Children.Add(ShelfPage(true));
            return page;
        }

        private void RefreshOverview()
        {
            if (clockHome==null) return;
            clockHome.Text=DateTime.Now.ToString("HH:mm");
            PaintMedia();
            RefreshAudioKeys(); PaintBattery(ReadBattery());
            if(master.IsMouseCaptureWithin) return;
            syncingVolume=true;
            try {
                if(DateTime.Now>=deviceCheck){
                    deviceCheck=DateTime.Now.AddSeconds(4);
                    if(device!=null) device.Dispose();
                    device=null;
                    using(var endpoints=new MMDeviceEnumerator())
                        device=endpoints.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                    
                }
                master.IsEnabled=device!=null;
                if(device==null) { outputName.Text=L.T("no.audio.output"); return; }

                if(outputName.ToolTip==null || outputName.Tag!=device){outputName.Text=device.FriendlyName;outputName.ToolTip=outputName.Text;outputName.Tag=device;}
                master.Value=device.AudioEndpointVolume.MasterVolumeLevelScalar*100;
                volumePercent.Text=device.AudioEndpointVolume.Mute ? L.T("off.3") : Math.Round(master.Value)+"%";
            } catch { master.IsEnabled=false; outputName.Text=L.T("audio.output.unavailable"); }
            finally { syncingVolume=false; }
        }

    }
}
