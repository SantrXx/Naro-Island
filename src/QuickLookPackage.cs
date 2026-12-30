using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Collections.Generic;

namespace Naro
{
    internal static class QuickLookPackage
    {
        private const string ListName="naro-contents.txt";
        internal const string Url="https://github.com/QL-Win/QuickLook/releases/download/4.6.0/QuickLook-4.6.0.zip";
        internal const string Digest="A0F6CF0BB06252AE6DD499DEDD0939E68751B9FF9E38399D78B08A530CD6F975";

        internal static string Destination(string root,string relative)
        {
            string path=Path.GetFullPath(root);
            foreach(string name in relative.Replace('/','\\').Split('\\')){
                if(name.Length==0 || name.EndsWith(".") || name.EndsWith(" ") ||
                   name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
                   System.Text.RegularExpressions.Regex.IsMatch(name,@"^(CON|AUX|PRN|NUL|COM[1-9]|LPT[1-9])(\.|$)",
                     System.Text.RegularExpressions.RegexOptions.IgnoreCase))throw new InvalidDataException(relative);
                path=Path.Combine(path,name);
                if((Directory.Exists(path) || File.Exists(path)) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                    throw new InvalidDataException(relative);
            }
            return path;
        }

        internal static void Extract(string archive,string dir,long limit,CancellationToken cancel)
        {
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var buffer=new byte[65536];
            using(var zip=ZipFile.OpenRead(archive))
            using(var files=new StreamWriter(Path.Combine(dir,ListName))){
                foreach(var entry in zip.Entries){
                    cancel.ThrowIfCancellationRequested();
                    string key=entry.FullName.Replace('/','\\');
                    if(!names.Add(key) || (entry.ExternalAttributes&0x400)!=0 ||
                        ((entry.ExternalAttributes>>16)&0xf000)==0xa000)throw new InvalidDataException(key);
                    if(key.EndsWith("\\")){
                        files.WriteLine(key);
                        Directory.CreateDirectory(Destination(dir,key.TrimEnd('\\')));
                        continue;
                    }
                    var path=Destination(dir,key);
                    if(entry.Length>limit)throw new InvalidDataException(key);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    files.WriteLine(key);
                    using(var input=entry.Open())
                    using(var output=File.Open(path,FileMode.CreateNew,FileAccess.Write)){
                        int n;
                        while((n=input.Read(buffer,0,buffer.Length))>0){
                            cancel.ThrowIfCancellationRequested();
                            if((limit-=n)<0)throw new InvalidDataException(key);
                            output.Write(buffer,0,n);
                        }
                        if(output.Length!=entry.Length)throw new InvalidDataException(key);
                    }
                }
            }
            if(!names.Contains("QuickLook.exe") || !names.Contains("portable.lock") || limit!=0)
                throw new InvalidDataException("QuickLook 4.6.0");
        }
        // Keep QuickLook settings, caches and any user-installed plug-ins.
        internal static void Remove(string dir)
        {
            dir=Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar);
            string manifest=Destination(dir,ListName);
            if(File.Exists(manifest)){
                var dirs=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(var relative in File.ReadLines(manifest)){
                    bool folder=relative.EndsWith("\\");
                    string path=Destination(dir,folder?relative.TrimEnd('\\'):relative);
                    if(folder)dirs.Add(path);
                    else if(File.Exists(path))File.Delete(path);
                    for(var parent=Path.GetDirectoryName(path);parent!=dir && parent!=null;parent=Path.GetDirectoryName(parent))
                        dirs.Add(parent);
                }
                foreach(var path in dirs.OrderByDescending(s=>s.Length))
                    if(Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any())Directory.Delete(path);
                File.Delete(manifest);
            }
            File.Delete(Path.Combine(dir,"disabled"));
            if(!Directory.EnumerateFileSystemEntries(dir).Any())Directory.Delete(dir);
        }
    }
}
