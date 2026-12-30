using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Naro
{
    internal static class TinySpeech
    {
        internal static string Language(string value)
        {
            value=(value??"").Trim().ToLowerInvariant();
            if(value!="ru" && value!="en" && value!="uk")throw new ArgumentException(L.T("tiny.lang"));
            return value;
        }

        static string Stamp(long ms,bool vtt)
        {
            return (ms/3600000).ToString("00")+TimeSpan.FromMilliseconds(ms).ToString(@"\:mm\:ss")+
                (vtt?".":",")+(ms%1000).ToString("000");
        }

        internal static string Run(EnginePackage engine,string lang,string format,Action<Stream> feed,
            CancellationToken stop,Action<string> preview=null)
        {
            if(!engine.Ready)throw new IOException(L.T("ext.absent"));
            var start=new ProcessStartInfo(Path.Combine(Path.GetDirectoryName(typeof(TinySpeech).Assembly.Location),"NaroSpeech.exe"),Language(lang)){
                WorkingDirectory=engine.Root,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
                RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8};
            using(var process=Process.Start(start))
            using(stop.Register(()=>{try{process.Kill();}catch(Exception){}})){
                var write=Task.Run(()=>{
                    using(var output=process.StandardInput.BaseStream)feed(output);
                });
                var text=new StringBuilder();
                bool vtt=format=="vtt";
                var captions=new StringBuilder(vtt?"WEBVTT\n\n":"");
                var phrase=new StringBuilder();
                long first=0,last=0;
                int index=0;
                Action flush=()=>{
                    if(phrase.Length==0)return;
                    if(!vtt)captions.Append(++index).Append('\n');
                    captions.Append(Stamp(first,vtt)).Append(" --> ").Append(Stamp(Math.Max(first+1,last),vtt))
                        .Append('\n').Append(phrase).Append("\n\n");
                    phrase.Clear();
                };
                try{
                    string line;
                    while((line=process.StandardOutput.ReadLine())!=null){
                        stop.ThrowIfCancellationRequested();
                        var fields=line.Split('\t');
                        if(fields[0]=="P"){
                            if(preview!=null){
                                int n=Math.Min(110,text.Length);
                                preview(text.ToString(text.Length-n,n)+" "+fields[1]);
                            }
                            continue;
                        }
                        if(fields.Length!=5 || fields[0]!="W")throw new InvalidDataException();
                        long begin=long.Parse(fields[1]),end=long.Parse(fields[2]);
                        string word=fields[4];
                        if(begin-last>850 || begin-first>=5000 || phrase.Length+word.Length>52)flush();
                        if(phrase.Length==0)first=begin;
                        if(fields[3]=="0"){
                            if(phrase.Length>0)phrase.Append(' ');
                            if(text.Length>0)text.Append(' ');
                        }
                        text.Append(word);phrase.Append(word);last=end;
                        if(word.EndsWith(".") || word.EndsWith("!") || word.EndsWith("?"))flush();
                    }
                    process.WaitForExit();
                    stop.ThrowIfCancellationRequested();
                    if(process.ExitCode!=0)throw new IOException("TinyASR · "+process.ExitCode);
                    write.GetAwaiter().GetResult();
                    flush();
                    if(text.Length==0)throw new IOException(L.T("no.speech.recognized.wav.saved"));
                    return format=="txt"?text.ToString():captions.ToString();
                }finally{if(!process.HasExited)try{process.Kill();}catch(Exception){}}
            }
        }

        internal static string FileText(EnginePackage engine,string path,string language,string format,CancellationToken cancel)
        {
            return Run(engine,language,format,output=>{
                using(var wave=new NAudio.Wave.WaveFileReader(path)){
                    var f=wave.WaveFormat;
                    if(f.SampleRate!=16000 || f.Channels!=1 || f.BitsPerSample!=16 || f.Encoding!=NAudio.Wave.WaveFormatEncoding.Pcm)
                        throw new InvalidDataException("TinyASR · WAV PCM 16 kHz / 16 bit / mono");
                    wave.CopyTo(output,32768);
                }
            },cancel);
        }
    }

    internal sealed partial class NaroWindow
    {
        private NotchMessage live;
        private async Task RecordLive(string path,Settings options)
        {
            var engine=new EnginePackage("TinyASR");
            var lang=TinySpeech.Language(options.VoiceLanguage);
            if(!await EnsurePackage(engine))return;
            var message=new NotchMessage{Kind="tiny.live",Text="…"};
            using(var queue=new BlockingCollection<byte[]>(64))
            using(var cancel=new CancellationTokenSource()){
                bool overflow=false;
                var recording=new VoiceRecorder(path,chunk=>{if(!queue.TryAdd(chunk))overflow=true;});
                voice=recording;live=message;
                if(activeNotice!=null && !activeNotice.Alarm)DismissNotice();
                UpdateMode();
                var recognition=Task.Run(()=>TinySpeech.Run(engine,lang,"txt",output=>{
                    foreach(var chunk in queue.GetConsumingEnumerable(cancel.Token))output.Write(chunk,0,chunk.Length);
                },cancel.Token,partial=>Dispatcher.BeginInvoke(new Action(()=>{
                    if(live!=message)return;
                    string value=partial.Trim();
                    message.Text=value.Length>62?"…"+value.Substring(value.Length-61):value;
                    if(activeNotice==message)noticeText.Text=message.Text;
                }))));
                IntPtr target=IntPtr.Zero;
                Exception failure=null;
                try{
                    try{
                        if(await Task.WhenAny(recording.Completion,recognition)==recognition)recording.Stop();
                        await recording.Completion;
                        target=Platform.ActiveWindow();
                        if(!quitting)Result(path,path);
                    }catch(Exception ex){failure=ex;cancel.Cancel();}
                    finally{
                        voice=null;recording.Dispose();voiceProcessing=true;queue.CompleteAdding();
                        live=null;
                        if(activeNotice==message)DismissNotice();
                        UpdateMode();
                    }
                    if(failure!=null){try{await recognition;}catch{}throw failure;}
                    if(quitting)cancel.Cancel();
                    string text;
                    try{text=await recognition;}
                    catch(IOException){if(!overflow)throw;text=null;}
                    if(overflow && !quitting)text=await Task.Run(()=>TinySpeech.FileText(engine,path,lang,"txt",cancel.Token));
                    if(!quitting)await FinishTranscript(path,target,text);
                }finally{cancel.Cancel();}
            }
        }
    }
}
