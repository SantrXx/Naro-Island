using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Naro
{
    internal static class Conversions
    {
        internal static bool CanCopy(SpeechEngine.StreamInfo[] streams,string format)
        {
            if(format=="mkv")return streams.All(s=>s.codec_type!="data");
            var video=format=="webm"?new[]{"vp8","vp9","av1"}:new[]{"h264","hevc","av1","mpeg4","vp9"};
            var audio=format=="webm"?new[]{"opus","vorbis"}:new[]{"aac","mp3","ac3","alac","eac3","opus"};
            return streams.All(s=>s.codec_type=="video"?video.Contains(s.codec_name):s.codec_type=="audio"?audio.Contains(s.codec_name):
                s.codec_type=="subtitle" && s.codec_name==(format=="webm"?"webvtt":"mov_text"));
        }
        internal static long VideoRate(long limit,double seconds,int audioCount)
        {
            if(limit<=0 || seconds<=0 || double.IsInfinity(seconds) || double.IsNaN(seconds))throw new ArgumentOutOfRangeException();
            long rate=(long)(limit*7.7/seconds)-128000L*audioCount;
            if(rate<32000)throw new IOException(L.T("media.limit"));
            return rate;
        }
        internal static string Convert(string source,string dir,string format,int quality,long limit,bool image,bool remux,
                                       CancellationToken cancel,Action<string> progress,EnginePackage engine=null)
        {
            string target=Path.Combine(dir,Path.GetFileNameWithoutExtension(source)+"."+format);
            target=FileOperations.Unique(target,p=>File.Exists(p)||Directory.Exists(p));
            string stem=Path.Combine(dir,Guid.NewGuid().ToString("N"));
            string temp=stem+"."+format;
            long actual=0;
            try{
                if(image){
                    var package=engine??new EnginePackage("image");
                    if(!package.Ready)throw new IOException(L.T("ext.absent"));
                    for(int i=0;i<7;i++){
                        int current=Math.Max(5,quality-i*14);
                        progress(Path.GetFileName(source)+" · "+current);
                        MediaProcess.Run(Path.Combine(Path.GetDirectoryName(typeof(Conversions).Assembly.Location),"NaroImage.exe"),cancel,
                            package.Root,source,temp,format,current.ToString());
                        actual=new FileInfo(temp).Length;
                        if(limit==0 || actual<=limit || current==5 || format=="png")break;
                        File.Delete(temp);
                    }
                }else{
                    var streams=SpeechEngine.Tracks(source,cancel);
                    if(!streams.Any(x=>x.codec_type=="video"))throw new InvalidDataException("Video");
                    var args=new List<string>{"-nostdin","-v","error","-n","-progress","pipe:1","-nostats","-protocol_whitelist","file,pipe","-i",source,"-map","0"};
                    if(remux){
                        if(!CanCopy(streams,format))throw new IOException(L.T("media.unavailable"));
                        args.AddRange(new[]{"-c","copy"});
                    }
                    else{
                        if(streams.Any(x=>x.codec_type!="video" && x.codec_type!="audio" && (x.codec_type!="subtitle" || format!="mkv")))
                            throw new IOException(L.T("media.loss"));
                        var codec=format=="webm"?"libvpx-vp9":"libx264";
                        args.AddRange(new[]{"-c:v",codec,"-c:a",format=="webm"?"libopus":"aac","-b:a","128k","-c:s","copy"});
                        if(limit>0){
                            if(streams.Count(x=>x.codec_type=="video")!=1)throw new IOException(L.T("media.limit"));
                            string duration=MediaProcess.Run(SpeechEngine.Probe(),cancel,"-v","error","-protocol_whitelist","file,pipe",
                                "-show_entries","format=duration","-of","csv=p=0","-i",source);
                            long rate=VideoRate(limit,double.Parse(duration.Trim(),CultureInfo.InvariantCulture),streams.Count(x=>x.codec_type=="audio"));
                            args.AddRange(new[]{"-b:v",rate.ToString(CultureInfo.InvariantCulture),"-passlogfile",stem});
                            progress("1/2 · "+Path.GetFileName(source));
                            var pass=args.ToArray();pass[3]="-y";
                            MediaProcess.Watch(ScreenRecorder.EncoderPath(),cancel,t=>progress("1/2 · "+t),pass.Concat(new[]{"-pass","1","-an","-sn","-f","null","NUL"}).ToArray());
                            args.AddRange(new[]{"-pass","2"});progress("2/2 · "+Path.GetFileName(source));
                        }else{
                            args.AddRange(new[]{"-crf",(40-quality*26/100).ToString()});
                            if(format=="webm")args.AddRange(new[]{"-b:v","0"});
                        }
                    }
                    args.Add(temp);
                    MediaProcess.Watch(ScreenRecorder.EncoderPath(),cancel,t=>progress((!remux && limit>0?"2/2 · ":"")+t),args.ToArray());
                    actual=new FileInfo(temp).Length;
                }
                cancel.ThrowIfCancellationRequested();
                if(actual==0 || (limit!=0 && actual>limit))throw new IOException(L.T("media.limit")+" · "+actual+" / "+limit);
                File.Move(temp,target);return target;
            }finally{
                File.Delete(temp);
                File.Delete(stem+"-0.log");File.Delete(stem+"-0.log.mbtree");
            }
        }
    }

    internal sealed partial class NaroWindow
    {
        private async Task ConversionForm(string[] paths,string command)
        {
            bool image=paths.All(p=>FileOperations.Kind(p)=="image");
            var window=ToolWindow(L.T(FileKey+command));
            var formats=new ComboBox{ItemsSource=image?new[]{"png","jpeg","webp"}:new[]{"mp4","mkv","webm"},SelectedIndex=image?2:0};
            var quality=new Slider{Minimum=5,Maximum=100,Value=82,TickFrequency=1,IsSnapToTickEnabled=true,AutoToolTipPlacement=System.Windows.Controls.Primitives.AutoToolTipPlacement.TopLeft};
            var size=Ui.Entry("0",L.T("media.max"));
            var directory=Ui.Entry(Path.GetDirectoryName(paths[0]),L.T("media.output"));
            var remux=new CheckBox{Content=L.T("media.remux"),Visibility=image?Visibility.Collapsed:Visibility.Visible};
            var hint=Ui.Hint(L.T("media.loss")+(image?"":"\nMP4 / MKV · H.264 + AAC   WebM · VP9 + Opus"));
            hint.TextWrapping=TextWrapping.Wrap;
            var qualityTitle=Ui.Hint("");
            Action updateQuality=()=>{
                decimal entered;
                bool limited=decimal.TryParse(size.Text.Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out entered) && entered>0;
                quality.IsEnabled=remux.IsChecked!=true && (image || !limited);
                qualityTitle.Text=L.T("media.quality")+(quality.IsEnabled?"  ·  "+(int)quality.Value:"  ·  —");
                quality.Opacity=quality.IsEnabled?1:.4;
            };
            quality.ValueChanged+=(s,e)=>updateQuality();
            size.TextChanged+=(s,e)=>updateQuality();
            updateQuality();
            var input=Ui.Hint(L.T("files.count",paths.Length)+" · "+L.T("files.bytes",paths.Sum(x=>new FileInfo(x).Length)));
            if(!image){
                if(!await EnsureEncoder(true))return;
                var streams=await Task.Run(()=>SpeechEngine.Tracks(paths[0],CancellationToken.None));
                Action compatible=()=>{
                    remux.IsEnabled=Conversions.CanCopy(streams,(string)formats.SelectedItem);
                    if(!remux.IsEnabled)remux.IsChecked=false;
                    remux.ToolTip=remux.IsEnabled?null:L.T("media.unavailable");
                };
                formats.SelectionChanged+=(o,e)=>compatible();compatible();
                remux.Checked+=(o,e)=>updateQuality();
                remux.Unchecked+=(o,e)=>updateQuality();
                hint.Text+="\n"+string.Join(" · ",streams.Select(s=>s.codec_type+" / "+s.codec_name));
            }
            var submit=Ui.Primary(L.T("rec.start"),()=>window.DialogResult=true);
            window.Content=Ui.Card(Ui.Stack(input,Ui.Hint(L.T("rec.format")),formats,remux,qualityTitle,quality,
                Ui.Hint(L.T("media.max")),size,Ui.Hint(L.T("media.output")),directory,hint,Ui.Row(submit,Ui.Button(L.T("cancel"),window.Close))));
            dialogDepth++;
            try{if(window.ShowDialog()!=true)return;}finally{dialogDepth--;}
            decimal mb;
            if(!decimal.TryParse(size.Text.Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out mb) || mb<0 || mb>1000000 || (mb>0 && mb<.000001m))
                throw new ArgumentException(L.T("media.max"));
            string dir=directory.Text,ext=(string)formats.SelectedItem;
            if(!Directory.Exists(dir))throw new DirectoryNotFoundException(dir);
            int level=(int)quality.Value;
            bool copy=remux.IsChecked==true;
            if(image){if(!await EnsurePackage(new EnginePackage("image")))return;}
            foreach(string path in paths){
                QueueFileJob(L.T(FileKey+command)+" · "+Path.GetFileName(path),(token,progress)=>
                    Conversions.Convert(path,dir,ext,level,(long)(mb*1000000),image,copy,token,progress));
            }
        }
    }
}
