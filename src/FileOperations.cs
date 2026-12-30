using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;

namespace Naro
{
    internal static class FileOperations
    {
        internal static string Kind(string path)
        {
            if (Directory.Exists(path)) return "folder";
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (new[]{".jpg",".jpeg",".png",".bmp",".gif",".tiff",".tif",".webp"}.Contains(ext)) return "image";
            if (new[]{".mp4",".mkv",".webm",".mov",".avi",".m4v"}.Contains(ext)) return "video";
            if (new[]{".wav",".mp3",".ogg",".aac",".m4a",".flac",".opus",".wma"}.Contains(ext)) return "audio";
            return "other";
        }

        internal static string[] Commands(string[] paths)
        {
            if (paths.Length == 0) return new string[0];
            var actions = new List<string>{"shelf","send"};
            if (paths.Length > 1)
            {
                actions.Add("zip");
                if (paths.All(x => Kind(x)=="image")) actions.AddRange(new[]{"compress","convert"});
            }
            else
            {
                switch (Kind(paths[0]))
                {
                    case "image": actions.AddRange(new[]{"edit","compress","convert","ocr","qr","preview"}); break;
                    case "video": actions.AddRange(new[]{"compress","convert","transcribe","subtitles","preview"}); break;
                    case "audio": actions.AddRange(new[]{"transcribe","subtitles","preview"}); break;
                    default: actions.Add("preview"); break;
                }
                actions.Add("zip");
            }
            return actions.ToArray();
        }

        internal static string Unique(string path, Func<string,bool> taken)
        {
            var name = Path.GetFileNameWithoutExtension(path);
            var ext = Path.GetExtension(path);
            var dir = Path.GetDirectoryName(path) ?? "";
            string candidate = path;
            for (int i=2; taken(candidate); i++)
                candidate = Path.Combine(dir, name+" ("+i+")"+ext);
            return candidate;
        }

        internal static void Archive(string[] paths, string destination, CancellationToken token, Action<string> progress)
        {
            destination = Path.GetFullPath(destination);
            var temp = Path.Combine(Path.GetDirectoryName(destination),Guid.NewGuid().ToString("N")+".partial");
            var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var buffer = new byte[81920];
            bool owned = false;
            try
            {
                using (var output = new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    owned = true;
                    using (var zip = new ZipArchive(output,ZipArchiveMode.Create,false,System.Text.Encoding.UTF8))
                    foreach (var source in paths)
                    {
                        token.ThrowIfCancellationRequested();
                        string full = Path.GetFullPath(source).TrimEnd('\\','/');
                        var name = Path.GetFileName(full);
                        if (string.IsNullOrEmpty(name) || name.Contains(":")) throw new IOException(L.T("select.a.file.or.folder"));
                        name = Unique(name,roots.Contains);
                        roots.Add(name);
                        Add(zip,full,name,destination,temp,buffer,token,progress);
                    }
                }
                token.ThrowIfCancellationRequested();
                File.Move(temp,destination);
                owned = false;
            }
            finally { if (owned) File.Delete(temp); }
        }

        private static void Add(ZipArchive zip,string source,string name,string target,string temp,byte[] buffer,
                                CancellationToken token, Action<string> progress)
        {
            token.ThrowIfCancellationRequested();
            if (source.Equals(target,StringComparison.OrdinalIgnoreCase) || source.Equals(temp,StringComparison.OrdinalIgnoreCase)) return;
            var attributes = File.GetAttributes(source);
            if ((attributes & FileAttributes.ReparsePoint)!=0)
                throw new IOException(L.T("symbolic.links.and.online.only.files")+" "+source);
            if ((attributes & FileAttributes.Directory)!=0)
            {
                zip.CreateEntry(name+"/");
                foreach (var child in Directory.EnumerateFileSystemEntries(source))
                    Add(zip,child,name+"/"+Path.GetFileName(child),target,temp,buffer,token,progress);
                return;
            }
            progress(name);
            using (var input = File.OpenRead(source))
            using (var stream = zip.CreateEntry(name).Open())
            {
                int count;
                int prior=-1;
                while ((count = input.Read(buffer,0,buffer.Length)) > 0)
                {
                    token.ThrowIfCancellationRequested();
                    stream.Write(buffer,0,count);
                    int percent=(int)(100.0*input.Position/Math.Max(1L,input.Length));
                    if(percent!=prior){prior=percent;progress(percent+"% · "+name);}
                }
            }
        }
    }
}
