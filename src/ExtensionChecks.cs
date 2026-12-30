using System;
using System.IO;
using System.Text;
using System.Threading;

namespace Naro
{
    internal static partial class SelfTest
    {
        internal static int TestMediaExtension(string directory,string archive)
        {
            var report=new StringBuilder();
            var dir=Directory.CreateDirectory(Path.Combine(directory,Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                var app=new MediaExtension(Path.Combine(dir,"Модули Naro"));
                var none=CancellationToken.None;
                var progress=new Progress<int>();
                bool low=false;
                try{MediaExtension.RequireSpace(1);}catch(IOException){low=true;}
                Assert(low,"Low space rejected",report);
                if(archive=="--download")app.Install(progress,none).GetAwaiter().GetResult();
                else app.InstallArchive(archive,progress,none);
                Assert(app.Enabled && File.Exists(app.Binary("ffprobe")) && app.InstalledVersion==MediaExtension.Version,
                    "Install FFmpeg and FFprobe",report);
                string current=app.Binary("ffmpeg");
                report.AppendLine("CHECK  FFmpeg 720p 30 frames "+app.Benchmark(none)+" ms");
                string corrupt=Path.Combine(dir,"bad.zip");
                using(var stream=File.Create(corrupt))stream.SetLength(114768076);
                bool rejected=false;
                try{app.InstallArchive(corrupt,progress,none);}catch(InvalidDataException){rejected=true;}
                finally{File.Delete(corrupt);}
                Assert(rejected && app.Binary("ffmpeg")==current,"Hash mismatch preserves installation",report);
                try{app.InstallArchive(corrupt,progress,new CancellationToken(true));}
                catch(OperationCanceledException){Assert(app.Enabled,"Cancelled install preserves active version",report);}
                app.Enable(false);
                Assert(app.Binary("ffmpeg")==null && app.Installed,"Disable extension",report);
                app.Enable(true);
                if(archive!="--download"){
                    app.InstallArchive(archive,progress,none);
                    Assert(app.Enabled && app.Binary("ffmpeg")!=current && !File.Exists(current),"Atomic update",report);
                }
                var result=Path.Combine(app.Root,"user.mp4");
                File.WriteAllText(result,"test");
                app.Remove();
                Assert(!app.Installed && File.ReadAllText(result)=="test","Uninstall preserves results",report);
                return 0;
            }
            catch(Exception e){report.AppendLine("FAIL  "+e);return 1;}
            finally{File.WriteAllText(Path.Combine(dir,"extension.txt"),report.ToString());}
        }
    }
}
