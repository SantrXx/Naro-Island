using System;
using System.Diagnostics;

using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls.Primitives;
using Windows.Media.Control;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private Slider timeline;
        private TextBlock elapsedLabel, remainingLabel;
        private Button heart;
        private bool paintingTime, seekable, sending;
        private int seekNumber;
        private double startSeconds, duration, position, rate=1;
        private DateTime timelineAt, holdPosition, holdStatus, nextPaint;
        private bool liking;
        private string likeSource="";
        private bool? trackLiked;
        private bool readingTrackLike;
        private DateTime nextTrackLike;
        private readonly Stopwatch transportClock=Stopwatch.StartNew();
        private double sampledAt;

        private UIElement TransportBar(){
            var rail=new DockPanel();
            elapsedLabel=Single("0:00",11,"Muted");
            remainingLabel=Single("",11,"Muted");
            elapsedLabel.VerticalAlignment=remainingLabel.VerticalAlignment=VerticalAlignment.Center;
            DockPanel.SetDock(remainingLabel,Dock.Right);
            rail.Children.Add(remainingLabel);
            rail.Children.Add(elapsedLabel);
            timeline=new Slider{Minimum=0, Maximum=1, IsMoveToPointEnabled=true, Margin=new Thickness(9,0,9,0)};
            System.Windows.Automation.AutomationProperties.SetName(timeline,L.T("seek"));
            timeline.ValueChanged+=(s,e)=>{
                if(paintingTime || timeline!=s)return;
                ShowTime(e.NewValue);
                if(!timeline.IsMouseCaptureWithin) Seek(e.NewValue);
            };
            timeline.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent,new MouseButtonEventHandler((s,e)=>{
                if(s==timeline && timeline.IsEnabled && timeline.IsMouseCaptureWithin) Seek(timeline.Value);
            }),true);
            rail.Children.Add(timeline);
            heart=Small("\uEB51",L.T("like"),Like);
            transport.Width=transport.Height=31;
            transport.Background=Ui.Brush("Pearl");
            ((TextBlock)transport.Content).Foreground=Ui.Brush("Deep");
            ((TextBlock)transport.Content).FontSize=14;
            rail.Margin=new Thickness(0,3,0,0);
            return rail;
        }

        private static string TimeMark(double seconds){
            var t=TimeSpan.FromSeconds(Math.Max(0,Math.Floor(seconds)));
            return (int)t.TotalMinutes+":"+t.Seconds.ToString("00");
        }
        private void ShowTime(double value){
            elapsedLabel.Text=duration>0 ? TimeMark(value)+" / "+TimeMark(duration) : "0:00";
            remainingLabel.Text=duration>0 ? "−"+TimeMark(Math.Floor(duration)-Math.Floor(value)) : "";
        }
        private void PaintTimeline(){
            if(!expanded || cover==null || timeline==null || timeline.IsMouseCaptureWithin)return;
            double seconds=position+(isPlaying ? (transportClock.Elapsed.TotalSeconds-sampledAt)*rate : 0);
            paintingTime=true;
            timeline.Maximum=Math.Max(1,duration);
            timeline.Value=Math.Max(0,Math.Min(duration,seconds));
            timeline.IsEnabled=seekable && duration>0;
            timeline.Opacity=timeline.IsEnabled?1:.42;
            paintingTime=false;
            ShowTime(timeline.Value);
        }

        private void ReadTimeline(GlobalSystemMediaTransportControlsSessionPlaybackInfo playback,bool changed){
            if(changed){holdStatus=DateTime.MinValue;isPlaying=playback.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;holdPosition=DateTime.MinValue;seekNumber++;timelineAt=DateTime.MinValue;}
            seekable=playback.Controls.IsPlaybackPositionEnabled;
            rate=playback.PlaybackRate??1;
            if(rate<=0)rate=1;
            var t=media.GetTimelineProperties();
            if(t==null){duration=0;seekable=false;return;}
            startSeconds=t.StartTime.TotalSeconds;
            duration=Math.Max(0,(t.EndTime-t.StartTime).TotalSeconds);
            if(duration==0)duration=Math.Max(0,(t.MaxSeekTime-t.StartTime).TotalSeconds);
            if(DateTime.UtcNow<holdPosition)return;
            if(changed || timelineAt!=t.LastUpdatedTime.UtcDateTime || !isPlaying){
                timelineAt=t.LastUpdatedTime.UtcDateTime;
                double lag=(DateTime.UtcNow-timelineAt).TotalSeconds;
                position=t.Position.TotalSeconds-startSeconds+(isPlaying && lag>0 && lag<86400 ? lag*rate:0);
                sampledAt=transportClock.Elapsed.TotalSeconds;
            }
        }

        private async void Seek(double seconds){
            if(media==null || !seekable || duration<=0)return;
            var session=media;
            await RequestSeek(seconds,ticks=>WinRt.Wait<bool>(session.TryChangePlaybackPositionAsync(ticks)));
        }
        private async Task RequestSeek(double seconds,Func<long,Task<bool>> send){
            int request=++seekNumber;
            double before=position,stamp=sampledAt;
            position=Math.Max(0,Math.Min(seconds,duration)); sampledAt=transportClock.Elapsed.TotalSeconds;
            holdPosition=DateTime.UtcNow.AddSeconds(1.2);
            timelineAt=DateTime.MinValue;
            try{
                await Task.Delay(60);
                if(request!=seekNumber || quitting)return;
                if(!await send(TimeSpan.FromSeconds(startSeconds+position).Ticks))
                    throw new InvalidOperationException();
            }catch(Exception){
                if(request==seekNumber){position=before;sampledAt=stamp;holdPosition=DateTime.MinValue;PaintTimeline();SetStatus(L.T("the.player.did.not.seek"));}
            }
        }

        private void PaintHeart(){
            bool filled=trackLiked==true;
            heart.Content=new System.Windows.Shapes.Path{
                Data=Geometry.Parse("M9,16 L2,9 C-3,3 4,-2 9,4 C14,-2 21,3 16,9 Z"),
                StrokeDashArray=trackLiked.HasValue?null:new DoubleCollection{2,1.6},
                Stroke=Ui.Brush(filled?"AccentInk":"Muted"), StrokeThickness=1.5,
                Fill=filled ? Ui.Brush("Accent") : Brushes.Transparent, Stretch=Stretch.Uniform,
                Height=15,Width=17};
            heart.IsEnabled=!liking && media!=null && likeSource!="";
            ToolTipService.SetShowOnDisabled(heart,true);
            heart.ToolTip=likeSource=="" ? L.T("likes.are.available.in.the.yandex") :
                L.T(!trackLiked.HasValue?"like.unknown":filled?"like.remove":"like.2")+likeSource;
            System.Windows.Automation.AutomationProperties.SetName(heart, (string)heart.ToolTip);
        }

        private async void PollTrackLike()
        {
            if (!expanded || cover==null || heart == null || media == null || likeSource == "" ||
                quitting || liking || readingTrackLike || DateTime.UtcNow < nextTrackLike) return;
            var track = identity;
            readingTrackLike = true;
            try
            {
                var state = await Platform.TrackLike(likeSource,mediaTitle, false, () => !quitting && !liking && identity == track);
                if (!quitting && !liking && identity == track && trackLiked != state)
                {
                    trackLiked = state;
                    if (cover != null && heart != null) PaintHeart();
                }
            }
            finally
            {
                readingTrackLike = false;
                nextTrackLike = track==identity?DateTime.UtcNow.AddSeconds(trackLiked.HasValue?2:4):DateTime.MinValue;
            }
        }

        internal static string MusicClient(string id){
            if(string.IsNullOrEmpty(id))return "";
            if(id.IndexOf("AppleMusic",StringComparison.OrdinalIgnoreCase)>=0)return "AppleMusic";
            if(id.IndexOf("YouTube Music",StringComparison.OrdinalIgnoreCase)>=0)return "YouTube Music";
            if(id.IndexOf("spotify",StringComparison.OrdinalIgnoreCase)>=0)return "Spotify";
            if(id.IndexOf("Яндекс Музыка",StringComparison.OrdinalIgnoreCase)>=0 ||
               id.IndexOf("Яндекс.Музыка",StringComparison.OrdinalIgnoreCase)>=0 ||
               id.IndexOf("Yandex Music",StringComparison.OrdinalIgnoreCase)>=0 ||
               id.IndexOf("YandexMusic",StringComparison.OrdinalIgnoreCase)>=0)return "Яндекс Музыка";
            return "";
        }

        private async void Like(){
            if(liking || media==null || likeSource=="" || heart==null)return;
            liking=true;
            var source=likeSource; var key=identity;
            heart.IsEnabled=false;
            try{
                var info=await WinRt.Wait<GlobalSystemMediaTransportControlsSessionMediaProperties>(media.TryGetMediaPropertiesAsync());
                if(quitting || key!=identity || info.Title!=mediaTitle || source!=likeSource)return;
                Func<bool> current=()=>!quitting && key==identity && source==likeSource;
                bool? state;
                if(source=="Spotify"){
                    var before=trackLiked;
                    if(!await Platform.SendLike(source,current))throw new InvalidOperationException();
                    await Task.Delay(350);
                    state=await Platform.TrackLike(source,info.Title,false,current);
                    if(state==before)state=null;
                }else state=await Platform.TrackLike(source,info.Title,true,current);
                if(!current())return;
                trackLiked=state;
                nextTrackLike=DateTime.UtcNow.AddSeconds(1);
                SetStatus(!state.HasValue ? (source=="Spotify"?L.T("command.sent")+source:L.T(source=="Яндекс Музыка"?"like.unconfirmed":"open.the.player.and.try.again")) :
                    L.T(state.Value?"like.added":"like.removed")+source);
            }catch(Exception){SetStatus(L.T("open.the.player.and.try.again"));}
            finally{liking=false;if(cover!=null)PaintHeart();}
        }
    }

    internal static partial class Platform
    {
        [DllImport("user32.dll")]private static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")]internal static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")]private static extern uint SendInput(uint count,KeyInput[] input,int size);
        [StructLayout(LayoutKind.Explicit,Size=40)]
        private struct KeyInput{
            [FieldOffset(0)]public int Type;
            [FieldOffset(8)]public ushort Virtual;
            [FieldOffset(10)]public ushort Scan;
            [FieldOffset(12)]public uint Flags;
        }
        private static Process FindMusicWindow(string source)
        {
            Process found = null;
            foreach (var candidate in Process.GetProcessesByName(source))
            {
                try
                {
                    if (found == null && candidate.MainWindowHandle != IntPtr.Zero)
                    {
                        found = candidate;
                        continue;
                    }
                }
                catch (InvalidOperationException) { }
                candidate.Dispose();
            }
            return found;
        }

        internal static async Task<bool> SendLike(string source, Func<bool> isCurrentTrack)
        {
            if (source != "Spotify") return false;
            using (var app = FindMusicWindow(source))
            {
                if (app == null || Keyboard.Modifiers != ModifierKeys.None) return false;
                var window = app.MainWindowHandle;
                var origin = GetForegroundWindow();
                bool minimized = IsIconic(window);
                try
                {
                    if (minimized) ShowWindowAsync(window, 9);
                    SetForegroundWindow(window);
                    for (int attempt = 0; attempt < 12 && GetForegroundWindow() != window; attempt++)
                        await Task.Delay(25);
                    if (GetForegroundWindow() != window || Keyboard.Modifiers != ModifierKeys.None || !isCurrentTrack())
                        return false;

                    var events = new[]
                    {
                        new KeyInput { Type = 1, Virtual = 0x12 },
                        new KeyInput { Type = 1, Virtual = 0x10 },
                        new KeyInput { Type = 1, Virtual = 0x42 },
                        new KeyInput { Type = 1, Virtual = 0x42, Flags = 2 },
                        new KeyInput { Type = 1, Virtual = 0x10, Flags = 2 },
                        new KeyInput { Type = 1, Virtual = 0x12, Flags = 2 }
                    };
                    if (SendInput((uint)events.Length, events, Marshal.SizeOf(typeof(KeyInput))) != events.Length) return false;
                    await Task.Delay(160);
                    return true;
                }
                finally
                {
                    if (GetForegroundWindow() == window)
                    {
                        if (minimized) ShowWindowAsync(window, 7);
                        if (origin != IntPtr.Zero && origin != window) SetForegroundWindow(origin);
                    }
                }
            }
        }
    }
}
