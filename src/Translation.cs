using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Naro
{
    internal interface ITranslator
    {
        string Endpoint {get;}
        Task<string> Translate(string text,string source,CancellationToken cancel);
    }
    internal sealed class TranslationApi:ITranslator
    {
        readonly bool local;
        public TranslationApi(bool loopback){local=loopback;}
        public string Endpoint {get{return local?"http://127.0.0.1:5000/translate":"https://api.mymemory.translated.net/get";}}
        internal HttpRequestMessage Request(string text,string source)
        {
            if(string.IsNullOrWhiteSpace(text))throw new ArgumentException(L.T("win.manual"));
            string target=source=="en"?"ru":"en";
            if(local){
                var data=new JavaScriptSerializer().Serialize(new{q=text,source=source,target=target,format="text"});
                return new HttpRequestMessage(HttpMethod.Post,Endpoint){Content=new StringContent(data,Encoding.UTF8,"application/json")};
            }
            if(Encoding.UTF8.GetByteCount(text)>500)throw new ArgumentException(L.T("win.too"));
            return new HttpRequestMessage(HttpMethod.Get,Endpoint+"?langpair="+source+"%7C"+target+"&q="+Uri.EscapeDataString(text));
        }
        internal static System.Collections.Generic.IEnumerable<string> Split(string text)
        {
            var chars=text.ToCharArray();
            for(int start=0;start<text.Length;){
                int end=start,lastSpace=-1,bytes=0;
                while(end<text.Length){
                    int n=char.IsSurrogatePair(text,end)?2:1;
                    bytes+=Encoding.UTF8.GetByteCount(chars,end,n);
                    if(bytes>500)break;
                    end+=n;
                    if(char.IsWhiteSpace(text[end-1]))lastSpace=end;
                }
                if(end<text.Length && lastSpace>start)end=lastSpace;
                yield return text.Substring(start,end-start);
                start=end;
            }
        }
        public async Task<string> Translate(string text,string source,CancellationToken cancel)
        {
            if(local || Encoding.UTF8.GetByteCount(text)<=500)return await One(text,source,cancel).ConfigureAwait(false);
            if(text.Length>10000)throw new ArgumentException(L.T("tr.long"));
            var output=new StringBuilder();
            foreach(string part in Split(text)){
                cancel.ThrowIfCancellationRequested();
                string body=part.Trim();
                if(body.Length==0){output.Append(part);continue;}
                int offset=part.Length-part.TrimStart().Length;
                output.Append(part,0,offset);
                output.Append((await One(body,source,cancel).ConfigureAwait(false)).Trim());
                output.Append(part.Substring(offset+body.Length));
            }
            return output.ToString();
        }
        private async Task<string> One(string text,string source,CancellationToken cancel)
        {
            using(var request=Request(text,source))
            using(var client=new HttpClient(new HttpClientHandler{UseProxy=!local,AllowAutoRedirect=false})){
                client.Timeout=TimeSpan.FromSeconds(15);client.MaxResponseContentBufferSize=1024*1024;
                using(var reply=await client.SendAsync(request,cancel).ConfigureAwait(false)){
                    reply.EnsureSuccessStatusCode();
                    var body=await reply.Content.ReadAsStringAsync().ConfigureAwait(false);
                    var js=new JavaScriptSerializer();
                    string result=null;
                    if(local)result=js.Deserialize<Answer>(body).translatedText;
                    else{
                        var data=js.Deserialize<MemoryAnswer>(body);
                        if(data.responseStatus!=200)throw new IOException("MyMemory · "+data.responseStatus+" "+data.responseDetails);
                        if(data.responseData!=null)result=WebUtility.HtmlDecode(data.responseData.translatedText);
                    }
                    if(string.IsNullOrWhiteSpace(result))throw new InvalidDataException(L.T("win.empty"));
                    return result;
                }
            }
        }
        public sealed class Answer{public string translatedText{get;set;}}
        public sealed class MemoryAnswer{public string responseDetails{get;set;} public int responseStatus{get;set;}public Answer responseData{get;set;}}
    }

    internal sealed partial class NaroWindow
    {
        private bool translationPending;
        internal static int TranslationIndex(int direction,string text)
        {
            if(direction==1 || direction==2)return direction-1;
            return string.IsNullOrEmpty(text) || text.Any(c=>c>='А' && c<='я' || c=='Ё' || c=='ё')?0:1;
        }
        private sealed class TextSelection
        {
            internal string Text;
            internal bool AllowCopy;
        }

        private static TextSelection ReadSelection(IntPtr target)
        {
            var result=new TextSelection();
            try{
                if(target==IntPtr.Zero || Platform.ActiveWindow()!=target)return result;
                var field=AutomationElement.FocusedElement;
                if(field==null || field.Current.IsPassword)return result;
                var root=AutomationElement.FromHandle(target);
                bool sameProcess=field.Current.ProcessId==Platform.OwnerProcess(target);
                // Browser selections often live on a parent Document in another process.
                var node=field;
                bool belongs=false,canCopy=false;
                string selected=null;
                for(int i=0;i<32 && node!=null;i++){
                    if(node.Current.IsPassword)return result;
                    if(Automation.Compare(node,root))belongs=true;
                    var kind=node.Current.ControlType;
                    if(kind==ControlType.Edit || kind==ControlType.Document || node==field || kind==ControlType.Text){
                        if(string.IsNullOrEmpty(selected)){
                            var candidate=SelectedText(node);
                            if(candidate!=null)selected=candidate;
                        }
                        if((kind==ControlType.Edit || kind==ControlType.Document) &&
                            object.Equals(false,node.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty,true)))canCopy=true;
                        if(kind==ControlType.Edit)break;
                    }
                    if(belongs)break;
                    node=TreeWalker.ControlViewWalker.GetParent(node);
                }
                if(!belongs && !sameProcess){
                    // An embedded edit may have ended the text walk before reaching the top-level HWND.
                    for(int i=0;i<32 && node!=null;i++){
                        if(Automation.Compare(node,root))belongs=true;
                        node=TreeWalker.ControlViewWalker.GetParent(node);
                    }
                }
                if(!belongs && !(sameProcess && field.Current.HasKeyboardFocus))return result;
                if(Platform.ActiveWindow()!=target || !Automation.Compare(field,AutomationElement.FocusedElement))return result;
                result.Text=selected;
                result.AllowCopy=canCopy && sameProcess && field.Current.HasKeyboardFocus && selected==null &&
                    object.Equals(false,field.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty,true));
            }catch(Exception){}
            return result;
        }
        private static string SelectedText(AutomationElement field)
        {
            object pattern;
            if(field==null || field.Current.IsPassword ||
                (field.Current.ControlType==ControlType.Edit && !object.Equals(false,field.GetCurrentPropertyValue(AutomationElement.IsPasswordProperty,true))) ||
                !field.TryGetCurrentPattern(TextPattern.Pattern,out pattern))return null;
            var ranges=((TextPattern)pattern).GetSelection();
            if(ranges.Length!=1)return "";
            string selected=ranges[0].GetText(10001);
            return selected.Length<=10000?selected:"";
        }
        private async Task TranslateSelection(IntPtr target)
        {
            if(translationPending)return;
            translationPending=true;
            try{
                if(target==IntPtr.Zero)target=Platform.ActiveWindow();
                var local=System.Windows.Input.Keyboard.FocusedElement as TextBox;
                string text=null;
                if(target==handle && local!=null && local.IsKeyboardFocused)text=local.SelectedText;
                else{
                    var task=Task.Run(()=>ReadSelection(target));
                    var selection=await Task.WhenAny(task,Task.Delay(1800))==task?await task:null;
                    if(selection!=null){
                        text=selection.Text;
                        if(string.IsNullOrWhiteSpace(text) && selection.AllowCopy && target!=handle && !testMode)
                            text=await CopySelection(target);
                    }
                }
                if(!quitting && dialogDepth==0)TranslationWindow(Platform.ActiveWindow()==target?text:null);
            }finally{translationPending=false;}
        }
        private void TranslationWindow(string text)
        {
            var win=ToolWindow(L.T("win.translate"));
            var input=Ui.Editor(text??"",L.T("win.manual"),98);input.Tag=L.T("win.manual");
            var output=Ui.Editor("",L.T("win.translate"),98);output.IsReadOnly=true;
            int direction=TranslationIndex(settings.TranslationDirection,text);
            ITranslator provider=settings.UseOllama?(ITranslator)new OllamaTranslator(settings.OllamaModel):new TranslationApi(settings.LocalTranslation);
            var state=Ui.Hint("");state.TextWrapping=TextWrapping.Wrap;
            var start=Ui.Button(L.T("win.translate"),()=>{},true);
            var copy=Ui.Button(L.T("copy"),async()=>await CopyText(output.Text));copy.IsEnabled=false;
            var swap=Ui.Button("",()=>{});
            Action label=()=>swap.Content=direction==0?"RU  ⇄  EN":"EN  ⇄  RU";
            label();
            Action clear=()=>{output.Clear();copy.IsEnabled=false;state.Text="";};
            bool manual=false;
            input.TextChanged+=(o,e)=>{
                clear();
                if(!manual){direction=TranslationIndex(settings.TranslationDirection,input.Text);label();}
            };
            var stop=new CancellationTokenSource();
            Func<Task> translate=async ()=>{
                if(!start.IsEnabled)return;
                if(string.IsNullOrWhiteSpace(input.Text)){input.Focus();state.Text=L.T("win.manual");return;}
                if(!settings.LocalTranslation && !settings.AllowMyMemory){
                    if(!Confirm(L.T("win.agree"),L.T("confirm.yes"),win))return;
                    settings.AllowMyMemory=true;
                    try{store.Write("settings.json",settings);}
                    catch(Exception ex){settings.AllowMyMemory=false;state.Text=ex.Message;return;}
                }
                start.IsEnabled=swap.IsEnabled=false;input.IsReadOnly=true;
                clear();state.Text="…";
                try{
                    output.Text=await provider.Translate(input.Text,direction==0?"ru":"en",stop.Token);
                    copy.IsEnabled=true;state.Text="";
                }catch(ArgumentException ex){state.Text=ex.Message;}
                catch(Exception ex){
                    state.Text=settings.UseOllama?L.T("tr.ollama"):settings.LocalTranslation?L.T("tr.libre"):L.T("win.empty")+" · MyMemory";
                    state.Text+="\n"+ex.GetBaseException().Message;
                    start.Content=L.T("tr.retry");
                }
                finally{start.IsEnabled=swap.IsEnabled=true;input.IsReadOnly=false;}
            };
            start.Click+=async (s,e)=>await translate();
            swap.Click+=async (s,e)=>{
                manual=true;direction=1-direction;label();
                if(copy.IsEnabled)input.Text=output.Text;
                await translate();
            };
            win.Closed+=(o,e)=>stop.Cancel();
            win.Loaded+=async (s,e)=>await translate();
            win.Content=Ui.Card(Ui.Stack(Ui.Row(swap,Ui.Hint(settings.UseOllama?"Ollama · localhost":settings.LocalTranslation?"LibreTranslate · 127.0.0.1":"MyMemory")),
                input,output,state,Ui.Row(start,copy,Ui.Button(L.T("tr.paste"),async()=>{
                    if(!start.IsEnabled)return;
                    try{input.Text=Clipboard.GetText();}catch(Exception e){state.Text=e.Message;return;}
                    await translate();
                }))));
            dialogDepth++;
            try{win.ShowDialog();}finally{stop.Dispose();dialogDepth--;}
        }
    }
}
