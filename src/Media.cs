using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading.Tasks;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Manager=Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Session=Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private string preferredSource="";
        private void ChooseSession()
        {
            if(manager==null){PollMedia();return;}
            Safe(L.T("media.player"),()=>{
                var menu=new ContextMenu{MinWidth=215,MaxWidth=340};
                Action<string,string> add=(id,name)=>{
                    var option=new MenuItem{Header=Ui.Text(name,12),IsChecked=preferredSource==id};
                    option.Click+=(s,e)=>{preferredSource=id;pollAt=DateTime.MinValue;PollMedia();};
                    menu.Items.Add(option);
                };
                add("",L.T("automatic"));
                foreach(var session in manager.GetSessions()){
                    var id=session.SourceAppUserModelId;
                    var name=MusicClient(id);
                    add(id,name=="" ? Path.GetFileNameWithoutExtension(id.Split('!')[0]) : name);
                }
                dialogDepth++;
                menu.Closed+=(s,e)=>dialogDepth--;
                try{menu.IsOpen=true;}catch{dialogDepth--;throw;}
            });
        }
        private Manager manager;
        private Session media;
        private string mediaTitle="", performer="", identity="";
        private bool isPlaying, mediaBusy, canPrevious, canNext, canToggle;
        private DateTime pollAt;
        private ImageBrush artwork;
        private Border playerCard;
        private Brush albumBrush;
        private Color? albumColor;
        private DateTime retryArtwork;

        private string heartState;
        private Button paintedHeart;
        private void PaintMedia()
        {
            if(cover==null) return;
            bool active=media!=null || mediaTitle!="";
            trackInfo.Visibility=active?Visibility.Visible:Visibility.Collapsed;
            if(shelfList!=null) shelfList.MaxHeight=active?48:123;
            PaintTimeline();
            var state=likeSource+"|"+trackLiked;
            if(heartState!=state || paintedHeart!=heart){PaintHeart();heartState=state;paintedHeart=heart;}
            song.Text=string.IsNullOrWhiteSpace(mediaTitle) ? L.T("nothing.playing") : mediaTitle;
            artist.Text=media==null ? L.T("no.active.player") : performer;
            song.ToolTip=L.T("choose.player")+song.Text; artist.ToolTip=artist.Text;
            ((TextBlock)transport.Content).Text=isPlaying ? "\uE769" : "\uE768";
            previous.IsEnabled=canPrevious; following.IsEnabled=canNext;
            transport.IsEnabled=canToggle;
            playerCard.Background=artwork==null ? Ui.Brush("Player") : albumBrush;
            if(artwork!=null){cover.Background=artwork; cover.Child=null;}
            else if(cover.Child==null){
                cover.Background=Brushes.Transparent;
                var glyph=Surface.Lens("music",44,"Accent");
                cover.Child=glyph;
            }
        }

        private async void PollMedia()
        {
            if(quitting || mediaBusy || sending || DateTime.UtcNow<pollAt) return;
            mediaBusy=true;
            pollAt=DateTime.UtcNow.AddMilliseconds(expanded?800:3500);
            try {
                if(manager==null) manager=await WinRt.Wait<Manager>(Manager.RequestAsync());
                var current=manager.GetCurrentSession();
                Session chosen=null;
                if(preferredSource!="")
                    foreach(var option in manager.GetSessions())
                        if(option.SourceAppUserModelId==preferredSource){chosen=option;break;}
                if(chosen!=null)current=chosen;
                else if(current==null || current.GetPlaybackInfo().PlaybackStatus!=GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
                    foreach(var session in manager.GetSessions())
                        if(session.GetPlaybackInfo().PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing){ current=session; break; }
                if(sending)return;
                if(current==null){ ResetMedia(); return; }
                var play=current.GetPlaybackInfo();
                var info=await WinRt.Wait<GlobalSystemMediaTransportControlsSessionMediaProperties>(current.TryGetMediaPropertiesAsync());
                if(sending || quitting)return;
                media=current;
                if(DateTime.UtcNow>=holdStatus) isPlaying=play.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                likeSource=MusicClient(current.SourceAppUserModelId);
                canPrevious=play.Controls.IsPreviousEnabled; canNext=play.Controls.IsNextEnabled;
                canToggle=play.Controls.IsPlayPauseToggleEnabled || (isPlaying ? play.Controls.IsPauseEnabled : play.Controls.IsPlayEnabled);
                mediaTitle=info.Title;
                performer=string.IsNullOrEmpty(info.Artist) ? info.AlbumArtist : info.Artist;
                if(string.IsNullOrEmpty(performer)) performer=current.SourceAppUserModelId.Split('!')[0].Split('_')[0];
                string id=current.SourceAppUserModelId+"\n"+mediaTitle+"\n"+performer+"\n"+info.AlbumTitle;
                try{ReadTimeline(play,id!=identity);}catch(Exception){duration=0;seekable=false;}
                if(id!=identity){
                    identity=id;
                    trackLiked = null;
                    nextTrackLike = DateTime.MinValue;
                    artwork=null;
                    albumColor=null;
                    retryArtwork=DateTime.MinValue;
                }
                if (artwork == null && info.Thumbnail != null && DateTime.UtcNow >= retryArtwork) {
                    retryArtwork=DateTime.UtcNow.AddSeconds(15);
                    try{
                        using(var thumb=await WinRt.Wait<IRandomAccessStreamWithContentType>(info.Thumbnail.OpenReadAsync())){
                            if(thumb.Size>8000000 || thumb.Size==0)return;
                            var bytes=new byte[(int)thumb.Size];
                            using(var reader=new DataReader(thumb.GetInputStreamAt(0))){
                                if(await WinRt.Wait<uint>(reader.LoadAsync((uint)bytes.Length))!=bytes.Length)return;
                                reader.ReadBytes(bytes);
                            }
                            var result=await Task.Run(()=>{
                                using(var stream=new MemoryStream(bytes)){
                                    var image=new BitmapImage();
                                    image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;
                                    image.StreamSource=stream;image.DecodePixelWidth=180;image.EndInit();
                                    if(image.PixelHeight>2048)throw new InvalidDataException();
                                    image.Freeze();
                                    var color=ArtworkColor(image);
                                    var fill=color.HasValue?AlbumBackground(color):null;
                                    if(fill!=null)fill.Freeze();
                                    return new {image,color,fill};
                                }
                            });
                            if(id!=identity || quitting)return;
                            albumColor=result.color;
                            albumBrush=result.fill??Ui.Brush("Player");
                            artwork=new ImageBrush(result.image){Stretch=Stretch.UniformToFill};
                        }
                    }catch(Exception){ artwork=null; }
                }
            }catch(Exception){manager=null;ResetMedia();pollAt=DateTime.UtcNow.AddSeconds(5);}
            finally {
                mediaBusy=false;
                if (!quitting) {
                    SyncArtworkTheme();
                    PaintMedia();
                    PollTrackLike();
                }
            }
        }

        private void ResetMedia(){
            albumColor=null;
            seekNumber++;seekable=false;holdPosition=holdStatus=DateTime.MinValue;
            media=null; likeSource="";duration=position=0;trackLiked=null; identity=mediaTitle=performer=""; artwork=null;
            canPrevious=canNext=canToggle=isPlaying=false;
        }

        private async void MediaCommand(int direction){
            var session=media;
            if(session==null || sending || quitting)return;
            await SendTransport(direction,old=>{
                var action=direction<0 ? session.TrySkipPreviousAsync() : direction>0 ? session.TrySkipNextAsync() :
                    session.GetPlaybackInfo().Controls.IsPlayPauseToggleEnabled ? session.TryTogglePlayPauseAsync() :
                    old ? session.TryPauseAsync() : session.TryPlayAsync();
                return WinRt.Wait<bool>(action);
            });
            if(direction!=0)await Task.Delay(180);
            pollAt=DateTime.MinValue;PollMedia();
        }
        private async Task SendTransport(int direction,Func<bool,Task<bool>> execute){
            if(sending || quitting)return;
            bool old=isPlaying;
            double priorPosition=position,priorSample=sampledAt;
            sending=true;
            if(direction!=0){seekNumber++;holdPosition=DateTime.MinValue;}
            if(direction==0){
                if(old)position+=(transportClock.Elapsed.TotalSeconds-sampledAt)*rate;
                sampledAt=transportClock.Elapsed.TotalSeconds;
                holdStatus=holdPosition=DateTime.UtcNow.AddMilliseconds(550);
                isPlaying=!old;
                PaintMedia();
            }
            try{
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
                if(quitting || !await execute(old))throw new InvalidOperationException();
            }catch(Exception){
                holdStatus=holdPosition=DateTime.MinValue; position=priorPosition;sampledAt=priorSample;isPlaying=old;PaintMedia();
                SetStatus(L.T("the.player.rejected.the.command"));
            }finally{sending=false;}
        }
        private async Task ProbeMedia(StringBuilder report){
            PollMedia();
            for(int i=0;i<50 && mediaBusy;i++)await Task.Delay(50);
            if(manager!=null){
                foreach(var choice in manager.GetSessions()){
                    if(MusicClient(choice.SourceAppUserModelId)=="")continue;
                    preferredSource=choice.SourceAppUserModelId;
                    pollAt=DateTime.MinValue;PollMedia();
                    for(int i=0;i<50 && mediaBusy;i++)await Task.Delay(50);
                    break;
                }
            }
            report.AppendLine(manager==null ? "LIMIT  Windows media unavailable" : media==null ?
                "PASS  Windows media session manager (idle)" : "PASS  Windows media session metadata");
        }
    }
}
