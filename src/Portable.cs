using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace Naro
{
    internal static class Portable
    {
        internal static readonly string[] Files=("Naro.exe NaroMeter.exe NaroImage.exe NaroSpeech.exe PresentMon.exe PresentMon.LICENSE PresentMon.NOTICES "+
            "NAudio.Core.dll NAudio.Wasapi.dll NAudio.LICENSE zxing.dll ZXing.LICENSE UnitsNet.dll UnitsNet.LICENSE FuzzySharp.dll FuzzySharp.LICENSE "+
            "TinyASR.LICENSE Silero.LICENSE RustStd.NOTICES README.md README.en.md THIRD_PARTY_NOTICES.md LICENSE.txt").Split(' ');

        internal static void Extract(string archive,string stage,string expected,CancellationToken cancel)
        {
            using(var zip=ZipFile.OpenRead(archive)){
                var needed=new HashSet<string>(Files,StringComparer.Ordinal);
                long remaining=128*1024*1024;
                foreach(var entry in zip.Entries){
                    cancel.ThrowIfCancellationRequested();
                    if(!needed.Remove(entry.FullName) || entry.Length<1 || (remaining-=entry.Length)<0)
                        throw new InvalidDataException(entry.FullName);
                    using(var input=entry.Open())
                    using(var output=File.Open(Path.Combine(stage,entry.FullName),FileMode.CreateNew,FileAccess.Write)){
                        int n;var bytes=new byte[65536];
                        while((n=input.Read(bytes,0,bytes.Length))>0){
                            cancel.ThrowIfCancellationRequested();
                            if(output.Length+n>entry.Length)throw new InvalidDataException();
                            output.Write(bytes,0,n);
                        }
                        if(output.Length!=entry.Length)throw new InvalidDataException();
                    }
                }
                if(needed.Count!=0 || FileVersionInfo.GetVersionInfo(Path.Combine(stage,"Naro.exe")).ProductVersion!=expected)
                    throw new InvalidDataException("Naro.exe · "+expected);
            }
        }

        internal static void Replace(string root,string stage,Action launch)
        {
            string backup=Directory.CreateDirectory(Path.Combine(stage,"previous")).FullName;
            var moved=new Stack<string>();
            var installed=new Stack<string>();
            try{
                foreach(var name in Files){
                    string path=Path.Combine(root,name);
                    if(File.Exists(path)){
                        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException(path);
                        File.Move(path,Path.Combine(backup,name));moved.Push(name);
                    }
                    File.Move(Path.Combine(stage,name),path);installed.Push(name);
                }
                launch();
            }catch{
                foreach(string name in installed)File.Move(Path.Combine(root,name),Path.Combine(stage,name));
                foreach(string name in moved)File.Move(Path.Combine(backup,name),Path.Combine(root,name));
                throw;
            }
        }
    }
}
