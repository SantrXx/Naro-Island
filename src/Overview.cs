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
        private StackPanel trackInfo;
        private TextBlock clockHome, song, artist, outputName, volumePercent;
        private Button transport;
        private Slider master;
        private Border cover;
        private Button previous, following;
        private bool syncingVolume;
        private MMDevice device;
        private int audioRevision;
        private bool samplingAudio;
        private sealed class AudioSnapshot
        {
            internal string Id,Name;
            internal bool? OutputMute,InputMute;
            internal float Volume;
        }
        private static AudioSnapshot ReadAudio()
        {
            var result=new AudioSnapshot();
            try{
                using(var devices=new MMDeviceEnumerator())
                using(var endpoint=devices.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia)){
                    result.Volume=endpoint.AudioEndpointVolume.MasterVolumeLevelScalar;
                    result.OutputMute=endpoint.AudioEndpointVolume.Mute;
                    result.Name=endpoint.FriendlyName;
                    result.Id=endpoint.ID;
                }
            }catch(Exception){result.OutputMute=null;}
            try{result.InputMute=AudioMute(DataFlow.Capture,null,false);}catch(Exception){}
            return result;
        }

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

        private Button QuickAction(string command, string label, Action click)
        {
            string hint=Shortcut(command,"");
            if(hint.Length>0) label+="   "+hint;
            var button=Ui.Button(label, click);
            if (command == "voice") KeepDictationFocus(button);
            if (command == "shot" || command == "video") AttachCaptureMenu(button, command);
            if (command == "time") AttachTimerMenu(button);
            var symbol = Surface.Glyph(command,"KeyInk",20);
            var scale = new ScaleTransform();
            symbol.RenderTransformOrigin = new Point(.5,.5);
            symbol.RenderTransform = scale;
            button.Content = symbol;
            Action<bool> highlight = over => {
                var halo = button.Template.FindName("Halo",button) as Border;
                if (halo == null) return;
                double target = over ? 1.09 : 1;
                EaseKey(halo, UIElement.OpacityProperty, over ? 1 : 0);
                EaseKey(scale, ScaleTransform.ScaleXProperty, target);
                EaseKey(scale, ScaleTransform.ScaleYProperty, target);
            };
            button.MouseEnter += (s,e) => highlight(true);
            button.MouseLeave += (s,e) => highlight(false);
            button.Template=(ControlTemplate)Application.Current.FindResource("QuickAction");
            button.ToolTip=button.ContextMenu == null ? label : label + Environment.NewLine +
                L.T(command == "time" ? "timer.right.click" : "capture.right.click");
            button.Height=38;
            button.Margin=new Thickness(1,0,1,0);
            button.Padding=new Thickness(0);
            button.Background=Brushes.Transparent;
            ToolTipService.SetInitialShowDelay(button,450);
            ToolTipService.SetBetweenShowDelay(button,0);
            return button;
        }

        private void EaseKey(System.Windows.Media.Animation.IAnimatable item, DependencyProperty property, double target)
        {
            var owner = (DependencyObject)item;
            double start = (double)owner.GetValue(property);
            item.BeginAnimation(property,null);
            owner.SetValue(property,target);
            if (!settings.Animate || start == target) return;
            var animation = new System.Windows.Media.Animation.DoubleAnimation(start,target,TimeSpan.FromMilliseconds(145)) {
                FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop,
                EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
            };
            item.BeginAnimation(property,animation);
        }

        private UIElement HomePage()
        {
            clockHome = Single("", 39, "Ink");
            clockHome.FontWeight=FontWeights.SemiBold;
            dateLabel = Single("", 13, "Muted");
            var quick = Ui.Tiles(10,
                QuickAction("shot",L.T("ui.capture.selected.area"), async () => await RunCapture("shot",false)),
                QuickAction("video",L.T("ui.start.or.stop.screen.recording"), async () => await RunCapture("video",true)),
                QuickAction("ocr",L.T("ui.recognize.screen.text"), async () => await RunCapture("ocr",false)),
                QuickAction("voice",L.T("dictation"), async () => await ToggleVoice()),
                QuickAction("clipboard",L.T("clipboard.3"), () => Navigate("work","clipboard",true)),
                QuickAction("notes",L.T("notes"), () => Navigate("work","notes")),
                QuickAction("qr",L.T("ui.read.qr.code.and.open.link"), async () => await RunCapture("qr",false)),
                QuickAction("time",L.T("timer"), () => Navigate("work","time")),
                QuickAction("vpn",L.T("ui.connect.or.disconnect.vpn"), async () => await ChangeVpn()),
                QuickAction("bt","Bluetooth", async () => await ChangeBluetooth()));
            var toolbar=quick;
            toolbar.Margin=new Thickness(0,0,0,10);
            song = Single("", 15,"Ink");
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
            outputName = Single("",12,"Muted");
            outputName.Margin = new Thickness(5,0,0,2);
            var audio = new DockPanel();
            var mixer = Small("\uE9E9",L.T("ui.app.volume.mixer"),()=>OpenPath(Path.Combine(Environment.SystemDirectory,"SndVol.exe")));
            var sound = speakerKey=AudioButton(DataFlow.Render);
            volumePercent = Single("",12,"Ink");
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
                if (syncingVolume || s!=master) return;
                audioRevision++;
                Safe(L.T("ui.volume"),()=> {
                    if(device==null)using(var endpoints=new MMDeviceEnumerator())
                        device=endpoints.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
                    device.AudioEndpointVolume.MasterVolumeLevelScalar=(float)e.NewValue/100;
                    if(e.NewValue>0) device.AudioEndpointVolume.Mute=false;
                    volumePercent.Text=Math.Round(e.NewValue)+"%";
                });
            };
            audio.Children.Add(master);
            previous.Content=Surface.Glyph("previous","Pearl",18);
            following.Content=Surface.Glyph("next","Pearl",18);
            mixer.Content=Surface.Glyph("settings","Muted",17);
            var seek = TransportBar();
            var controls = new StackPanel { Orientation=Orientation.Horizontal, VerticalAlignment=VerticalAlignment.Center,
                Children={previous,transport,following,heart} };
            DockPanel.SetDock(controls,Dock.Right);
            row.Children.Insert(0,controls);
            var outputRow=new DockPanel();
            outputName.VerticalAlignment=VerticalAlignment.Center;
            outputRow.Children.Add(outputName);
            trackInfo = Ui.Stack(row,seek);
            trackInfo.Margin=new Thickness(4,2,4,5);
            var player=new Border{Padding=new Thickness(9,9,9,4),Child=Ui.Stack(trackInfo,outputRow,audio)};
            var soundCard = playerCard = Ui.Card(new Grid{Children={CreateSpectrum(),player}},10);
            soundCard.Padding=new Thickness(0);
            soundCard.Background=artwork==null ? Ui.Brush("Player") : albumBrush;
            var page = new DockPanel();
            var info = ClockRow();
            reminderPreview = Single("",12,"Muted");
            reminderPreview.VerticalAlignment=VerticalAlignment.Center;
            var reminderTitle=homeUpcomingLabel=Single(L.T("up.next"),13,"Ink");
            reminderTitle.Margin=new Thickness(0,0,14,0);
            var more=Small("\uE72A",L.T("time"),()=>Navigate("work","time"));
            more.Content=Surface.Glyph("chevron","Muted",15);
            homeTimerAction = Ui.Button(L.T("pause"), ToggleActiveTimer, true);
            homeTimerAction.MinHeight = 26;
            homeTimerAction.Padding = new Thickness(11,2,11,2);
            homeTimerAction.Margin = new Thickness(0,0,4,0);
            homeTimerAction.VerticalAlignment = VerticalAlignment.Center;
            var reminder=upcomingRow=CardTop("bell",reminderTitle,new StackPanel { Orientation=Orientation.Horizontal, Children={homeTimerAction,more} });
            reminder.Children.Add(reminderPreview);
            reminder.Margin=new Thickness(7,0,2,6);
            var widgets=Ui.Stack(info,toolbar,soundCard,reminder);
            if(settings.Telemetry) widgets.Children.Add(HardwareCard());
            DockPanel.SetDock(widgets,Dock.Top);
            page.Children.Add(widgets);
            page.Children.Add(ShelfPage(true));
            return page;
        }

        private void RefreshOverview()
        {
            if (clockHome==null) return;
            clockHome.Text=DateTime.Now.ToString("HH:mm");
            PaintMedia();
            PaintBattery(ReadBattery());
            SampleAudio();
        }

        private async void SampleAudio()
        {
            if(samplingAudio || master.IsMouseCaptureWithin || quitting)return;
            int request=audioRevision;
            samplingAudio=true;
            AudioSnapshot snapshot;
            try{snapshot=await System.Threading.Tasks.Task.Run(()=>ReadAudio());}
            finally{samplingAudio=false;}
            if(quitting || !expanded || clockHome==null || master.IsMouseCaptureWithin)return;
            if(request!=audioRevision){SampleAudio();return;}
            syncingVolume=true;
            try{
                PaintAudio(speakerKey,DataFlow.Render,snapshot.OutputMute);
                PaintAudio(micKey,DataFlow.Capture,snapshot.InputMute);
                if(device!=null && device.ID!=snapshot.Id)ReleaseEndpoint();
                if(spectrumDevice!=null && spectrumDevice.ID!=snapshot.Id)StopSpectrum();
                master.IsEnabled=snapshot.OutputMute.HasValue;
                outputName.Text=snapshot.Name??L.T("audio.output.unavailable");
                outputName.ToolTip=snapshot.Name;
                if(!master.IsEnabled){volumePercent.Text="—";return;}
                master.Value=snapshot.Volume*100;
                volumePercent.Text=snapshot.OutputMute.Value?L.T("off.3"):Math.Round(master.Value)+"%";
            }catch(Exception){
                StopSpectrum();ReleaseEndpoint();
                master.IsEnabled=false;outputName.Text=L.T("audio.output.unavailable");
                volumePercent.Text="—";
            }finally{syncingVolume=false;}
        }

        private void ReleaseEndpoint()
        {
            var old = device;
            device = null;
            if (old == null) return;
            try { old.Dispose(); }
            catch (System.Runtime.InteropServices.COMException) { }
            catch (System.Runtime.InteropServices.InvalidComObjectException) { }
        }

    }
}
