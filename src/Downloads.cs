using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private FileSystemWatcher downloads;
        private readonly Dictionary<string,DateTime> arriving=new Dictionary<string,DateTime>(StringComparer.OrdinalIgnoreCase);
        private static string DownloadsDirectory(){
            string path=Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders",
                "{374DE290-123F-4565-9164-39C4925E467B}",null) as string;
            return string.IsNullOrEmpty(path)?Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads"):Environment.ExpandEnvironmentVariables(path);
        }
        private void WatchDownloads(string directory=null)
        {
            if(downloads!=null){ downloads.Dispose(); downloads=null; }
            arriving.Clear();
            if(!settings.NotifyDownloads || quitting) return;
            try {
                if(directory==null)directory=DownloadsDirectory();
                var watcher=downloads=new FileSystemWatcher(directory);
                watcher.NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.LastWrite|NotifyFilters.Size;
                FileSystemEventHandler queue=(s,e)=>Dispatcher.BeginInvoke(new Action(()=>{
                    if(watcher!=downloads || quitting) return;
                    string path=e.FullPath;
                    if(e.ChangeType==WatcherChangeTypes.Changed && !arriving.ContainsKey(path)) return;
                    if(Path.GetFileName(path).StartsWith(".") || path.StartsWith(watcher.Path+Path.DirectorySeparatorChar+"~") ||
                        new[]{".crdownload",".download",".part",".tmp",".partial",".opdownload",".aria2",".filepart",".!qb"}.Contains(Path.GetExtension(path).ToLowerInvariant())) return;
                    arriving[path]=DateTime.UtcNow;
                }));
                watcher.Created+=queue;
                watcher.Renamed+=(s,e)=>queue(s,e);
                watcher.Changed+=queue;
                watcher.EnableRaisingEvents=true;
            }catch(Exception e){ SetStatus(L.T("downloads.unavailable")+e.Message); }
        }
        private void PollDownloads()
        {
            foreach(var pair in arriving.Take(50).ToArray()){
                if((DateTime.UtcNow-pair.Value).TotalSeconds<2) continue;
                var path=pair.Key;
                try
                {
                    var attributes = File.GetAttributes(path);
                    if ((attributes & FileAttributes.Hidden) != 0) { arriving.Remove(path); continue; }
                    if ((attributes & FileAttributes.Directory) == 0)
                    {
                        using (var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                            if (file.Length == 0) { arriving.Remove(path); continue; }
                    }
                }
                catch (FileNotFoundException) { arriving.Remove(path); continue; }
                catch (DirectoryNotFoundException) { arriving.Remove(path); continue; }
                catch (IOException) { if ((DateTime.UtcNow - pair.Value).TotalHours > 2) arriving.Remove(path); continue; }
                catch(UnauthorizedAccessException){ arriving.Remove(path); continue; }
                arriving.Remove(path);
                EnqueueNotice("download.complete",Path.GetFileName(path),false,path);
            }
        }
        private static ProcessStartInfo NoticeFileCommand(string path, bool reveal)
        {
            if (!File.Exists(path) && !Directory.Exists(path))
                throw new IOException(L.T("the.file.was.moved.or.deleted"));
            if (!reveal) return new ProcessStartInfo(path) { UseShellExecute = true };
            return new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
                "/select,\"" + path + "\"") { UseShellExecute = false };
        }

        private void OpenNoticeFile(bool reveal)
        {
            if (activeNotice == null || activeNotice.FilePath == null) return;
            var path = activeNotice.FilePath;
            DismissNotice();
            Safe(L.T("downloads"), () =>
            {
                using (Process.Start(NoticeFileCommand(path, reveal))) { }
            });
        }
    }
}
