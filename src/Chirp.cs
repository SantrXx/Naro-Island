using System;
using System.IO;
using System.Media;
using System.Threading.Tasks;

namespace Naro
{
    internal static class Chirp
    {
        internal static string[] Names { get { return new[]{L.T("silent"),L.T("meow"),L.T("purr"),L.T("chime"),L.T("two.notes"),L.T("drop")}; } }
        internal static string[] Groups { get { return new[]{L.T("keyboard.layout"),L.T("devices"),L.T("power"),L.T("downloads"),L.T("capture"),L.T("timer"),L.T("reminders"),L.T("other")}; } }
        internal static readonly int[] Defaults={0,2,5,3,5,4,3,1};
        internal static int Group(string title,bool keyboard){
            if(keyboard)return 0;
            switch(L.LegacyKey(title)){
                case "devices":return 1;
                case "power":return 2;
                case "download.complete":return 3;
                case "screenshot":case "video":case "dictation":case "screen.text":case "QR":case "capture":return 4;
                case "timer":return 5;
                case "reminder":return 6;
                default:return 7;
            }
        }
        internal static int Tone(Settings settings,int group){
            var tones=settings.Tones;
            return tones!=null && group<tones.Length && tones[group]>=0 && tones[group]<Names.Length ? tones[group] : Defaults[group];
        }
        internal static byte[] Synthesize(int tone=1)
        {
            int count=new[]{0,4480,5850,5800,7500,2880}[tone];
            using(var wave=new MemoryStream())
            using(var writer=new BinaryWriter(wave)){
                VoiceRecorder.WriteWaveHeader(writer,count*2);
                double phase=0;
                for(int i=0;i<count;i++){
                    double t=i/(double)count;
                    double pitch=445+320*Math.Sin(Math.PI*Math.Pow(t,.8))-75*t+12*Math.Sin(14*Math.PI*t);
                    if(tone==2)pitch=198+21*Math.Sin(6*t);
                    if(tone==3)pitch=934;
                    if(tone==4){pitch=t<.44?586:879;t=t<.44?t/.44:(t-.44)/.56;}
                    if(tone==5)pitch=520+520*t*t;
                    phase+=2*Math.PI*pitch/16000;
                    double breath=Math.Sin(Math.PI*Math.Pow(t,.65));
                    double purr=.89+.11*Math.Cos(12*Math.PI*t);
                    double voice=Math.Sin(phase)+.28*Math.Sin(phase*2)+.09*Math.Sin(phase*3);
                    if(tone==2)purr=.6+.4*Math.Cos(17*Math.PI*t);
                    if(tone==3 || tone==4){
                        voice=Math.Sin(phase)+.23*Math.Sin(phase*2.01);
                        breath=Math.Min(1,t*28)*Math.Exp(-2.3*t)*(1-t);
                    }
                    writer.Write((short)(4600*voice*breath*breath*purr));
                }
                return wave.ToArray();
            }
        }
        private static readonly byte[][] sounds=new byte[Names.Length][];
        private static DateTime last;
        internal static void Play(int tone,bool preview=false)
        {
            if(tone<=0 || (!preview && (DateTime.UtcNow-last).TotalMilliseconds<600))return;
            var sound=sounds[tone] ?? (sounds[tone]=Synthesize(tone));
            last=DateTime.UtcNow;
            Task.Run(()=>{
                try{using(var input=new MemoryStream(sound))
                    using(var player=new SoundPlayer(input))player.PlaySync();}
                catch(Exception){ }
            });
        }
    }
}
