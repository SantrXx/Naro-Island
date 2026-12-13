using System;
using System.Collections.Generic;
using System.Data.OleDb;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Naro
{
    internal static class FileSearch
    {
        private static string Fold(string s){return s.ToLowerInvariant().Replace('ё','е');}
        private static readonly HashSet<string> Ignore=new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {"AppData","node_modules",".git","$Recycle.Bin","System Volume Information"};
        internal static int Rank(string path,string query,string[] words){
            string name=Fold(Path.GetFileName(path));
            foreach(string word in words)if(!name.Contains(word))return -1;
            return (name==query?0:Path.GetFileNameWithoutExtension(name)==query?1:
                name.StartsWith(query,StringComparison.Ordinal)?2:name.Contains(query)?3:4)*10000+name.Length*10+Math.Min(99,path.Length);
        }
        internal static string[] Sorted(IEnumerable<string> paths,string query){
            query=Fold(query);
            var words=query.Split(new[]{' ','*'},StringSplitOptions.RemoveEmptyEntries);
            return paths.Distinct(StringComparer.OrdinalIgnoreCase).Select(p=>new{p,score=Rank(p,query,words)})
                .Where(x=>x.score>=0).OrderBy(x=>x.score).ThenBy(x=>x.p).Take(40).Select(x=>x.p).ToArray();
        }
        private static readonly SemaphoreSlim indexLock=new SemaphoreSlim(1);
        internal static async Task<string[]> Index(string text,CancellationToken cancel){
            await indexLock.WaitAsync(cancel);
            try{
                return await Task.Run(()=>{
                    var result=new List<string>();
                    try{
                        var terms=text.Split(new[]{' ','*'},StringSplitOptions.RemoveEmptyEntries).Take(8).ToList();
                        if(terms.Count==0)return result.ToArray();
                        var clauses=terms.Select(t=>"System.FileName LIKE '%"+t.Replace("'","''").Replace("[","[[]").Replace("%","[%]").Replace("_","[_]")+"%'");
                        using(var db=new OleDbConnection("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';")){
                            db.Open();
                            using(var cmd=new OleDbCommand("SELECT TOP 400 System.ItemUrl FROM SYSTEMINDEX WHERE System.ItemUrl LIKE 'file:%' AND "+string.Join(" AND ",clauses),db)){
                                cmd.CommandTimeout=3;
                                using(var r=cmd.ExecuteReader()){
                                    while(!cancel.IsCancellationRequested && r.Read()){
                                        var url=r[0] as string;
                                        if(url==null || !url.StartsWith("file:",StringComparison.OrdinalIgnoreCase))continue;
                                        var p=url.Substring(5).TrimStart('/').Replace('/','\\');
                                        if(p.Length<3 || p[1]!=':' || p[2]!='\\')continue;
                                        if(p.Contains("%") && !File.Exists(p) && !Directory.Exists(p))p=Uri.UnescapeDataString(p);
                                        if(File.Exists(p)||Directory.Exists(p))result.Add(p);
                                    }
                                }
                            }
                        }
                    }catch(OleDbException){}catch(InvalidOperationException){}catch(ArgumentException){}catch(System.Runtime.InteropServices.COMException){}catch(NotSupportedException){}
                    return result.ToArray();
                },cancel);
            }finally{indexLock.Release();}
        }
        internal static bool Scope(ref string query,out string root){
            root=null;
            if(query.Length<3 || !char.IsLetter(query[0]) || query[1]!=':' || query[2]!='\\')return false;
            int pos=query.LastIndexOf('\\');
            root=query.Substring(0,pos+1);
            query=query.Substring(pos+1);
            return true;
        }
        internal static string[] Roots(){
            var home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return new[]{Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Path.Combine(home,"Downloads"),
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),
                Environment.GetFolderPath(Environment.SpecialFolder.Programs),Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),home};
        }
        internal static string[] Walk(string[] roots,string text,CancellationToken cancel){
            if(roots.Length==1 && new DriveInfo(roots[0].Substring(0,3)).DriveType==DriveType.Network)return new string[0];
            var queue=new Queue<string>(roots.Where(p=>!string.IsNullOrEmpty(p)));
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var hits=new List<string>();
            var watch=Stopwatch.StartNew();
            var query=Fold(text);
            var words=query.Split(new[]{' ','*'},StringSplitOptions.RemoveEmptyEntries);
            int count=0;
            while(queue.Count>0 && watch.ElapsedMilliseconds<3500 && count<110000 && hits.Count<1000){
                cancel.ThrowIfCancellationRequested();
                string folder=queue.Dequeue();
                if(!seen.Add(folder))continue;
                try{
                    foreach(var item in new DirectoryInfo(folder).EnumerateFileSystemInfos()){
                        cancel.ThrowIfCancellationRequested();
                        if(++count>110000 || hits.Count>=1000 || watch.ElapsedMilliseconds>=3500)break;
                        if((item.Attributes&(FileAttributes.Hidden|FileAttributes.System))!=0)continue;
                        if(text!="" && item is DirectoryInfo && !Ignore.Contains(item.Name) && (item.Attributes&FileAttributes.ReparsePoint)==0)
                            queue.Enqueue(item.FullName);
                        if(Rank(item.Name,query,words)>=0)hits.Add(item.FullName);
                    }
                }catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.SecurityException){}catch(ArgumentException){}
            }
            return hits.ToArray();
        }
    }
}
