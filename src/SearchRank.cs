using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Naro
{
    internal static class SearchRank
    {
        private const string Latin="qwertyuiop[]asdfghjkl;'zxcvbnm,.\u0060";
        private const string Russian="йцукенгшщзхъфывапролджэячсмитьбюё";
        internal static string Normalize(string value)
        {
            return value.Normalize(NormalizationForm.FormKC).ToLowerInvariant().Replace('ё','е').Trim();
        }
        internal static bool Plain(string text)
        {
            return text.Length>=2 && text.Length<=80 && text.IndexOfAny(new[]{'/','\\',':','*','?','@'})<0 &&
                !text.StartsWith("=") && !text.Contains("://");
        }
        internal static string Swap(string text)
        {
            if(!Plain(text))return text;
            var result=new StringBuilder();
            foreach(char c in text.ToLowerInvariant()){
                int i=Latin.IndexOf(c),j=Russian.IndexOf(c);
                result.Append(i>=0?Russian[i]:j>=0?Latin[j]:c);
            }
            return result.ToString();
        }
        internal static int Score(string name,string query,string other,bool fuzzy)
        {
            name=Normalize(name);
            if(name==query)return 0;
            if(name.StartsWith(query,StringComparison.Ordinal))return 1;
            if(name.Contains(" "+query) || name.Contains("-"+query))return 2;
            if(name.Contains(query))return 3;
            if(other.Length>=2 && name.Contains(other))return name==other?4:5;
            if(!fuzzy || query.Length<4 || name.Length>80 || Math.Abs(name.Length-query.Length)>Math.Max(2,query.Length/3))return 1000;
            int ratio=FuzzySharp.Fuzz.Ratio(query,name);
            return ratio>=77 ? 110-ratio : 1000;
        }
        internal static string[] Candidates(IEnumerable<string> candidates,string input,CancellationToken cancel)
        {
            if(!Plain(input))return new string[0];
            string q=Normalize(input),other=Normalize(Swap(input));
            return candidates.Take(700).Select(p=>{
                cancel.ThrowIfCancellationRequested();
                var name=Path.GetFileNameWithoutExtension(p);
                if(name.Equals("calc",StringComparison.OrdinalIgnoreCase))name=L.English?"Calculator":"Калькулятор";
                return new {path=p,score=Score(name,q,other,true)};
            }).Where(x=>x.score<1000).OrderBy(x=>x.score).ThenBy(x=>x.path.Length).Take(12).Select(x=>x.path).ToArray();
        }
        internal static string[] Merge(string[] programs,IEnumerable<string> paths,string input,bool scoped)
        {
            var exact=FileSearch.Sorted(paths,input);
            if(scoped || !Plain(input))return programs.Concat(exact).Distinct(StringComparer.OrdinalIgnoreCase).Take(60).ToArray();
            string q=Normalize(input),other=Normalize(Swap(input));
            return programs.Concat(exact).Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(p=>Score(Path.GetFileNameWithoutExtension(p),q,other,false)).Take(60).ToArray();
        }
        internal static IEnumerable<string> Recent()
        {
            string root=Environment.GetFolderPath(Environment.SpecialFolder.Recent);
            if(string.IsNullOrEmpty(root))return new string[0];
            try{return new DirectoryInfo(root).EnumerateFiles("*.lnk").Take(450).OrderByDescending(x=>x.LastWriteTimeUtc)
                .Take(120).Select(x=>x.FullName).ToArray();}
            catch(IOException){return new string[0];}catch(UnauthorizedAccessException){return new string[0];}
        }
    }
}
