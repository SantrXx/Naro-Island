using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.IO;

namespace Naro {
    // Decimal arithmetic only. User input is never evaluated by a script host.
    internal sealed class QuickQuery {
        string expression;
        int offset;
        bool Take(char c){
            if(offset>=expression.Length || expression[offset]!=c)return false;
            offset++;return true;
        }
        decimal Sum(){
            decimal value=Product();
            while(true){
                if(Take('+'))value+=Product();
                else if(Take('-'))value-=Product();
                else return value;
            }
        }
        decimal Product(){
            decimal value=Atom();
            while(true){
                if(Take('*'))value*=Atom();
                else if(Take('/'))value/=Atom();
                else return value;
            }
        }
        decimal Atom(){
            if(Take('-'))return -Atom();
            if(Take('+'))return Atom();
            decimal value;
            if(Take('(')){
                value=Sum();
                if(!Take(')'))throw new FormatException();
            }else{
                int start=offset;
                while(offset<expression.Length && (char.IsDigit(expression[offset]) || expression[offset]=='.'))offset++;
                value=decimal.Parse(expression.Substring(start,offset-start),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture);
            }
            return Take('%')?value/100:value;
        }
        static readonly string[] units={@"^(с|сек|секунд(?:а|у|ы|е|ах)?|s|sec|seconds?)$",@"^(м|мин|минут(?:а|у|ы|е|ах)?|m|min|minutes?)$",
            @"^(ч|час|часа|часов|часах|h|hr|hours?)$",@"^(д|дн|день|дня|дней|днях|сутки|суток|d|days?)$",@"^(нед|недел(?:я|и|ю|ь|ях)|w|weeks?)$"};
        static readonly int[] sizes={1,60,3600,86400,604800};
        static int Unit(string name){
            return Array.FindIndex(units,u=>Regex.IsMatch(name.TrimEnd('.'),u));
        }
        internal static decimal Seconds(string text){
            string s=text.ToLowerInvariant().Trim().Replace(',','.');
            decimal result=0;
            int pos=0;
            foreach(Match m in Regex.Matches(s,@"\G\s*(\d+(?:\.\d+)?)\s*([а-яa-z]+)\.?")){
                int index=Unit(m.Groups[2].Value);
                if(index<0)return -1;
                result+=decimal.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture)*sizes[index];
                pos+=m.Length;
            }
            return pos==s.Length && pos>0?result:-1;
        }
        static string Number(decimal value){return value.ToString("0.############", L.Culture);}
        internal static string Calculate(string input){
            if(input.Length>250)return null;
            string text=input.ToLowerInvariant().Trim().TrimStart('=').TrimEnd('=').Trim();
            try{
                var conversion=Regex.Match(text,@"^(.+?)\s*(?:в|to|in|→|->|=)\s*([a-zа-я]+\.?)$");
                if(conversion.Success){
                    int unit=Unit(conversion.Groups[2].Value);
                    decimal seconds=Seconds(conversion.Groups[1].Value);
                    if(unit>=0 && seconds>=0)return Number(seconds/sizes[unit])+" "+new[]{L.T("s"),L.T("min.2"),L.T("hr.2"),L.T("d.2"),L.T("wk.2")}[unit];
                }
                if(!Regex.IsMatch(text,@"^[0-9\s.,+\-*/×хx÷−()%:]+$") || !Regex.IsMatch(text,@"[+*/×хx÷−%:-]"))return null;
                var calc=new QuickQuery{expression=Regex.Replace(text,@"\s","").Replace(',','.').Replace('х','*').Replace('x','*').Replace('×','*').Replace('÷','/').Replace(':','/').Replace('−','-')};
                var result=calc.Sum();
                return calc.offset==calc.expression.Length?Number(result):null;
            }catch(DivideByZeroException){return L.T("division.by.zero");}
            catch(ArithmeticException){return L.T("number.is.too.large");}
            catch(FormatException){return null;}
        }

        internal static string Command(string input){
            var t=Regex.Replace(input.Trim().ToLowerInvariant(),@"\s+"," ");
            if(Regex.IsMatch(t,@"^/\s*(загрузки|загрузка|скачанные|downloads?|dl|загр)$"))return "downloads";
            var m=Regex.Match(t,@"^/\s*(микрофон|микро|мик|mic|microphone|звук|sound|audio)\s+(вкл|выкл|включить|выключить|отключить|on|off|mute|unmute|0|1)$");
            if(m.Success){
                bool off=Regex.IsMatch(m.Groups[2].Value,@"^(выкл|выключить|отключить|off|mute|0)$");
                return (Regex.IsMatch(m.Groups[1].Value,"^(звук|sound|audio)$")?"sound":"mic")+(off?"-off":"-on");
            }
            var timer=Regex.Match(t,@"^/\s*(?:таймер|таимер|тайм|timer|т|t)\s*(?:на\s+)?(.+)$");
            if(timer.Success){
                string arg=timer.Groups[1].Value;
                if(Regex.IsMatch(arg,@"^\d+([.,]\d+)?$"))arg+=L.T("min");
                try{
                    decimal seconds=Seconds(arg);
                    if(seconds>=1 && seconds<=86400 && seconds==decimal.Truncate(seconds))return "timer "+(int)seconds;
                }catch(ArithmeticException){}
            }
            return null;
        }
    }

    internal static class AppIndex {
        static readonly object gate=new object();
        static DateTime expires;
        static string[] programs;
        static IEnumerable<string> Scan(string path,int depth){
            if(depth>10 || string.IsNullOrEmpty(path))yield break;
            string[] children,links;
            try{
                if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)yield break;
                children=Directory.GetDirectories(path);
                links=Directory.GetFiles(path,"*.lnk");
            }catch{yield break;}
            foreach(var file in links)yield return file;
            foreach(var folder in children)foreach(var file in Scan(folder,depth+1))yield return file;
        }
        static string Key(string p){return Path.GetFileNameWithoutExtension(p).Replace(" ","").ToLowerInvariant();}
        internal static string[] Find(string input,System.Threading.CancellationToken cancel=default(System.Threading.CancellationToken)){
            if(input.Length<2 || input.IndexOfAny(Path.GetInvalidFileNameChars())>=0)return new string[0];
            string q=Key(input+".lnk");
            if(q=="windowspowershell" || q=="повершелл" || q=="пауэршелл")q="powershell";
            if(q.EndsWith(".exe"))q=q.Substring(0,q.Length-4);
            if(q.Length<2)return new string[0];
            lock(gate){
                if(programs==null || DateTime.UtcNow>=expires){
                    var builtins=new[]{@"WindowsPowerShell\v1.0\powershell.exe","notepad.exe","calc.exe","mspaint.exe","taskmgr.exe","cmd.exe","control.exe"};
                    programs=builtins.Select(p=>Path.Combine(Environment.SystemDirectory,p)).Where(File.Exists)
                        .Concat(Scan(Environment.GetFolderPath(Environment.SpecialFolder.Programs),0))
                        .Concat(Scan(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),0))
                        .Where(p=>!Regex.IsMatch(Key(p),"uninstall|удалить|деинстал") && Key(p)!="windowspowershell").GroupBy(Key).Select(g=>g.First()).ToArray();
                    expires=DateTime.UtcNow.AddMinutes(2);
                }
                var exact=programs.Where(p=>Key(p).Contains(q)).OrderBy(p=>Key(p)==q?0:Key(p).StartsWith(q)?1:2)
                    .ThenBy(p=>Key(p).Length).Take(5).ToArray();
                var variants=SearchRank.Candidates(programs.Take(580).Concat(SearchRank.Recent()),input,cancel);
                return exact.Concat(variants).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            }
        }
    }
}
