using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;

namespace Naro
{
    internal static class SpeechEngine
    {
        internal static string Probe()
        {
            var encoder=ScreenRecorder.EncoderPath();
            if(encoder==null)return null;
            var path=Path.Combine(Path.GetDirectoryName(encoder),"ffprobe.exe");
            return File.Exists(path)?path:null;
        }
        internal class Streams { public StreamInfo[] streams {get;set;} }
        internal class StreamInfo
        {
            public int index {get;set;}
            public string codec_name {get;set;}
            public string codec_type {get;set;}
            public int channels {get;set;}
            public Dictionary<string,string> tags {get;set;}
            public override string ToString()
            {return "#"+index+" · "+codec_name+" · "+channels+" ch"+(tags!=null && tags.ContainsKey("language")?" · "+tags["language"]:"");}
        }
        internal static StreamInfo[] Tracks(string path,CancellationToken cancel)
        {
            string json=MediaProcess.Run(Probe(),cancel,"-v","error","-protocol_whitelist","file,pipe","-show_entries",
                "stream=index,codec_name,codec_type,channels:stream_tags=language","-of","json","-i",path);
            return new JavaScriptSerializer().Deserialize<Streams>(json).streams;
        }
        internal static string Recognize(EnginePackage package,string path,string language,int track,string format,
            CancellationToken cancel,Action<string> progress,bool export)
        {
            if(!package.Ready)throw new IOException(L.T("ext.absent"));
            if(!new[]{"txt","srt","vtt"}.Contains(format))throw new ArgumentException("Format");
            string dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"Naro-"+Guid.NewGuid().ToString("N"))).FullName;
            try{
                if(track>=0){
                    var wav=Path.Combine(dir,"audio.wav");
                    progress("FFmpeg");
                    MediaProcess.Run(ScreenRecorder.EncoderPath(),cancel,"-v","error","-n","-protocol_whitelist","file,pipe","-i",path,
                        "-map","0:"+track,"-ar","16000","-ac","1","-c:a","pcm_s16le",wav);
                    path=Path.GetFullPath(path);
                    progress(package.Name);
                    return Process(package,wav,dir,path,language,format,export,cancel);
                }
                return Process(package,path,dir,path,language,format,export,cancel);
            }finally{
                foreach(var file in Directory.EnumerateFiles(dir))File.Delete(file);
                Directory.Delete(dir);
            }
        }
        private static string Process(EnginePackage package,string input,string dir,string original,string language,string format,bool export,CancellationToken cancel)
        {
            if(package.Telegram){
                var text=TinySpeech.FileText(package,input,language,format,cancel);
                if(!export)return text;
                var file=MediaProcess.Output(original,"."+format);
                var temp=Path.Combine(dir,"tiny."+format);
                File.WriteAllText(temp,text,new System.Text.UTF8Encoding(false));
                cancel.ThrowIfCancellationRequested();File.Copy(temp,file,false);return file;
            }
            var output=Path.Combine(dir,"result");
            if(string.IsNullOrWhiteSpace(language))language="auto";
            if(!System.Text.RegularExpressions.Regex.IsMatch(language,"^([a-zA-Z]{2}|auto)$"))throw new ArgumentException(L.T("media.language"));
            MediaProcess.Run(package.At("whisper-cli.exe"),cancel,"-ng","-m",package.At("model.bin"),"-f",input,"-l",language.ToLowerInvariant(),
                "-o"+format,"-of",output);
            var result=output+"."+format;
            cancel.ThrowIfCancellationRequested();
            if(!export)return File.ReadAllText(result).Trim();
            var target=MediaProcess.Output(original,"."+format);
            File.Copy(result,target,false);
            return target;
        }
    }
}
