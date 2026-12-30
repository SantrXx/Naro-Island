using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Naro
{
    // Common 48 kHz stereo timeline. A short holdback allows packets from both devices to arrive.
    internal sealed class AudioTimeline : IDisposable
    {
        private const int Rate=48000;
        private sealed class Track : IDisposable
        {
            internal MMDevice Endpoint;
            internal WasapiCapture Capture;
            internal readonly float[] Ring=new float[Rate*4];
            internal long End;
            internal float Peak;
            internal long PeakAt;
            public void Dispose()
            {
                try{if(Capture!=null)Capture.Dispose();}catch(Exception){}
                try{if(Endpoint!=null)Endpoint.Dispose();}catch(Exception){}
            }
        }
        private readonly Track[] tracks={new Track(),new Track()};
        private readonly object gate=new object();
        private readonly Stopwatch clock=new Stopwatch();
        private readonly CancellationTokenSource stop=new CancellationTokenSource();
        private long written;
        private Exception failure;
        private volatile bool closing;
        internal readonly Task<string> Completion;
        internal readonly bool Mic;
        internal bool Paused {get{lock(gate)return !clock.IsRunning;}}
        internal TimeSpan Elapsed {get{lock(gate)return clock.Elapsed;}}
        internal void Pause(){lock(gate){if(clock.IsRunning)clock.Stop();else if(!closing)clock.Start();}}
        internal float Peak(int index)
        {
            lock(gate){var t=tracks[index];return clock.IsRunning && clock.ElapsedMilliseconds-t.PeakAt<300?t.Peak:0;}
        }
        internal static long Frames(TimeSpan duration){return duration.Ticks*Rate/TimeSpan.TicksPerSecond;}
        internal static short Pcm(float a,float b,bool both){
            return (short)(Math.Max(-1,Math.Min(1,(a+b)*(both?.5:1)))*32767);
        }
        internal static void TestSilence(string path){
            using(var timeline=new AudioTimeline(path)){
                Thread.Sleep(150);
                timeline.Pause();
                var paused=timeline.Elapsed;
                Thread.Sleep(60);
                if(timeline.Elapsed!=paused)throw new IOException("Pause clock");
                timeline.Pause();
                Thread.Sleep(120);
                timeline.Stop();
                timeline.Completion.GetAwaiter().GetResult();
                using(var wave=new WaveFileReader(path)){
                    if(wave.Length!=Frames(timeline.Elapsed)*4 || wave.WaveFormat.SampleRate!=Rate)throw new IOException("Timeline duration");
                    var buffer=new byte[4096];int n;
                    while((n=wave.Read(buffer,0,buffer.Length))>0)
                        for(int i=0;i<n;i++)if(buffer[i]!=0)throw new IOException("Silence");
                }
            }
        }
        private AudioTimeline(string path){Start();Completion=Task.Run(()=>Write(path));}
        internal AudioTimeline(string path,Settings options,bool defer=false)
        {
            Mic=options.SoundSource!=0;
            try{
                if(options.SoundSource!=1)Open(0,options.SoundOutput);
                if(Mic)Open(1,options.SoundInput);
                if(!defer)Start();
                Completion=Task.Run(()=>Write(path));
            }catch{foreach(var track in tracks)track.Dispose();throw;}
        }
        internal void Start(){lock(gate)if(!closing)clock.Restart();}
        private void Open(int index,string id)
        {
            var track=tracks[index];
            using(var devices=new MMDeviceEnumerator()){
                track.Endpoint=string.IsNullOrEmpty(id)?devices.GetDefaultAudioEndpoint(index==0?DataFlow.Render:DataFlow.Capture,Role.Multimedia):devices.GetDevice(id);
            }
            var input=track.Capture=index==0?new WasapiLoopbackCapture(track.Endpoint):new WasapiCapture(track.Endpoint);
            var format=input.WaveFormat;
            if(!(format.Encoding==WaveFormatEncoding.IeeeFloat && format.BitsPerSample==32) &&
                !(format.Encoding==WaveFormatEncoding.Pcm && format.BitsPerSample==16))throw new NotSupportedException(format.ToString());
            input.DataAvailable+=(s,e)=>{
                try{lock(gate)if(clock.IsRunning && !closing)Push(track,e.Buffer,e.BytesRecorded,format);}
                catch(Exception ex){Fail(ex);}
            };
            input.RecordingStopped+=(s,e)=>{if(!closing)Fail(e.Exception??new IOException(L.T("rec.error")));};
            input.StartRecording();
        }
        private void Fail(Exception ex){lock(gate){if(closing)return;failure=ex;stop.Cancel();}}
        private static float Sample(byte[] bytes,int offset,int size)
        {return size==4?BitConverter.ToSingle(bytes,offset):BitConverter.ToInt16(bytes,offset)/32768f;}
        private void Push(Track t,byte[] buffer,int length,WaveFormat format)
        {
            int frames=length/format.BlockAlign;
            if(frames==0)return;
            int samples=(int)Math.Round(frames*(double)Rate/format.SampleRate);
            long start=Frames(clock.Elapsed)-samples;
            if(Math.Abs(start-t.End)<Rate/40)start=t.End;
            int size=format.BitsPerSample/8;
            float peak=0;
            for(int i=0;i<samples;i++){
                long frame=start+i;
                if(frame<written || frame>=written+Rate*2)continue;
                double pos=i*(double)format.SampleRate/Rate;
                int left=Math.Min(frames-1,(int)pos),right=Math.Min(frames-1,left+1);
                for(int ch=0;ch<2;ch++){
                    int offset=Math.Min(ch,format.Channels-1)*size;
                    float a=Sample(buffer,left*format.BlockAlign+offset,size);
                    float b=Sample(buffer,right*format.BlockAlign+offset,size);
                    float value=a+(b-a)*(float)(pos-left);
                    t.Ring[(frame*2+ch)%t.Ring.Length]=value;
                    peak=Math.Max(peak,Math.Abs(value));
                }
            }
            t.Peak=peak;t.PeakAt=clock.ElapsedMilliseconds;t.End=start+samples;
        }
        private string Write(string path)
        {
            string temp=path+"."+Guid.NewGuid().ToString("N")+".partial";
            var bytes=new byte[Rate/10*4];
            bool both=tracks[0].Capture!=null && tracks[1].Capture!=null;
            try{
                using(var writer=new WaveFileWriter(temp,new WaveFormat(Rate,16,2))){
                    while(true){
                        bool finish=stop.Token.WaitHandle.WaitOne(30);
                        while(true){
                            int count;
                            lock(gate){
                                if(finish){closing=true;clock.Stop();}
                                long end=Frames(clock.Elapsed)-(finish?0:Rate/3);
                                if(written>=end)break;
                                if(written>=1000000000)throw new IOException(L.T("rec.limit"));
                                count=(int)Math.Min(end-written,bytes.Length/4);
                                for(int i=0;i<count*2;i++){
                                    long k=(written*2+i)%tracks[0].Ring.Length;
                                    short sample=Pcm(tracks[0].Ring[k],tracks[1].Ring[k],both);
                                    bytes[i*2]=(byte)sample;bytes[i*2+1]=(byte)(sample>>8);
                                    tracks[0].Ring[k]=tracks[1].Ring[k]=0;
                                }
                                written+=count;
                            }
                            writer.Write(bytes,0,count*4);
                        }
                        if(finish)break;
                    }
                }
                if(failure!=null){
                    if(written>0)File.Move(temp,path);
                    throw new IOException(L.T("rec.error")+" · "+failure.Message+(written>0?" · "+path:""));
                }
                File.Move(temp,path);return path;
            }
            finally{
                lock(gate){closing=true;clock.Stop();}
                foreach(var track in tracks)track.Dispose();
                if(File.Exists(temp))File.Delete(temp);
            }
        }
        internal void Stop(){lock(gate){clock.Stop();stop.Cancel();}}
        public void Dispose(){Stop();try{Completion.GetAwaiter().GetResult();}finally{stop.Dispose();}}
    }
}
