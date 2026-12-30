using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private readonly Grid shellLayer=new Grid();
        private readonly TranslateTransform shellSlide=new TranslateTransform();
        private IntPtr finderOrigin;
        private Border finder;
        private TextBox queryBox;
        private ListBox matches;
        private Button webButton;
        private TextBlock finderHint;
        private CancellationTokenSource lookup;
        private int finderVersion;
        private bool finding,closingFinder;
        private string[] testFolders;
        private void ResultHeight(int count){
            double target=Math.Max(43,Math.Min(375,6+count*48));
            double previous=matches.ActualHeight;
            matches.BeginAnimation(HeightProperty,null);
            matches.Height=target;
            if(settings.Animate && previous>0 && previous!=target)
                matches.BeginAnimation(HeightProperty,new DoubleAnimation(previous,target,TimeSpan.FromMilliseconds(FinderMs())){
                    FillBehavior=FillBehavior.Stop,EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
        }
        private void CreateFinder(Grid root){
            var row=new DockPanel();
            var icon=Ui.Icon("\uE721","AccentInk",19);
            icon.Margin=new Thickness(3,0,12,5);
            row.Children.Add(icon);
            var close=Ui.IconButton("\uE711",L.T("close.search"),()=>CloseFinder(true));
            DockPanel.SetDock(close,Dock.Right);
            row.Children.Add(close);
            queryBox=Ui.Entry("",L.T("find.files"));
            queryBox.Tag=L.T("apps.files.calculations.and.commands");
            queryBox.MaxLength=250;
            queryBox.FontSize=16;
            queryBox.TextChanged+=(s,e)=>FindFiles();
            row.Children.Add(queryBox);
            matches=new ListBox{MinHeight=43,MaxHeight=375,Margin=new Thickness(0,4,0,9),IsTextSearchEnabled=false};
            matches.MouseDoubleClick+=(s,e)=>{
                if(!closingFinder && ItemsControl.ContainerFromElement(matches,e.OriginalSource as DependencyObject)!=null)UseMatch(false);
            };
            webButton=Ui.Button(L.T("search.the.web"),SearchWeb,true);
            webButton.Margin=new Thickness(0);
            var footer=new DockPanel();
            DockPanel.SetDock(webButton,Dock.Right);footer.Children.Add(webButton);
            var preview=Ui.Button(L.T("files.preview"),()=>{
                var selected=matches.SelectedItem as ListBoxItem;
                if(selected!=null && selected.Tag is string)PreviewFile((string)selected.Tag);
            });
            preview.ToolTip=L.T("files.space")+" · F3";
            preview.Visibility=Visibility.Collapsed;
            matches.SelectionChanged+=(s,e)=>{
                var selected=matches.SelectedItem as ListBoxItem;
                preview.Visibility=selected!=null && selected.Tag is string?Visibility.Visible:Visibility.Collapsed;
            };
            preview.Margin=new Thickness(0,0,5,0);
            DockPanel.SetDock(preview,Dock.Right);footer.Children.Add(preview);
            var hint=finderHint=Ui.Text(L.T("enter.to.open.ctrl.enter.to"),11,"Muted");
            hint.VerticalAlignment=VerticalAlignment.Center;hint.TextTrimming=TextTrimming.CharacterEllipsis;
            footer.Children.Add(hint);
            finder=new Border{VerticalAlignment=VerticalAlignment.Top,Background=Brushes.Black,
                Padding=new Thickness(18,19,18,16),CornerRadius=new CornerRadius(0,0,22,22),
                Child=Ui.Stack(row,matches,footer),Visibility=Visibility.Collapsed,
                RenderTransform=new TranslateTransform()};
            root.Children.Add(finder);
            Deactivated+=(s,e)=>{if(finding && !testMode && fileViewer==null)CloseFinder(true);};
        }
        private int FinderMs(){return settings.Animate?Math.Max(85,Math.Min(260,settings.MotionMs/2)):0;}
        private static void Tween(UIElement element,double from,double to,int ms){
            element.BeginAnimation(OpacityProperty,null);
            element.Opacity=to;
            if(ms>0)element.BeginAnimation(OpacityProperty,new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(ms)){
                EasingFunction=new SineEase(),FillBehavior=FillBehavior.Stop});
        }
        private void SlideFinder(double from,double to,int ms){
            Slide((TranslateTransform)finder.RenderTransform,from,to,ms);
        }
        private void Slide(TranslateTransform move,double from,double to,int ms){
            move.BeginAnimation(TranslateTransform.YProperty,null);move.Y=to;
            if(ms>0)move.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(ms)){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
        }
        private async void ToggleFinder(){
            if(finding){CloseFinder(true);return;}
            if(quitting || capturing || dialogDepth!=0)return;
            int version=++finderVersion,ms=FinderMs();
            finderOrigin=Platform.ActiveWindow();
            finding=true;closingFinder=false;
            overlayHidden=false;FadeOverlay(false,false);
            if(expanded)Collapse(settings.Animate);
            Activate();
            matches.MaxHeight=Math.Max(55,Math.Min(375,Height/(settings.Zoom/100.0)-158));
            shellLayer.IsHitTestVisible=false;
            Slide(shellSlide,shellSlide.Y,-Height,ms);
            KeyboardNavigation.SetTabNavigation(finder,KeyboardNavigationMode.Cycle);
            queryBox.Clear();
            FindFiles();
            finder.Visibility=Visibility.Visible;
            SlideFinder(-Height,-Height,0);
            finder.IsHitTestVisible=true;
            queryBox.Focus();Keyboard.Focus(queryBox);
            if(ms>0)await Task.Delay(ms);
            if(version!=finderVersion || quitting)return;
            shellLayer.Visibility=Visibility.Hidden;
            SlideFinder(-Math.Max(160,finder.ActualHeight),0,ms+ms/2);
        }
        private async void CloseFinder(bool animate){
            if(!finding || (closingFinder && animate))return;
            closingFinder=true;
            int version=++finderVersion,ms=animate?FinderMs():0;
            if(lookup!=null)lookup.Cancel();
            finder.IsHitTestVisible=false;
            if(!testMode && animate)Platform.ReturnFocus(handle,finderOrigin);
            SlideFinder(((TranslateTransform)finder.RenderTransform).Y,-Math.Max(160,finder.ActualHeight),ms);
            if(ms>0)await Task.Delay(ms);
            if(version!=finderVersion || quitting)return;
            finding=closingFinder=false;
            finder.Visibility=Visibility.Collapsed;
            matches.Items.Clear();queryBox.Clear();
            shellLayer.Visibility=Visibility.Visible;shellLayer.IsHitTestVisible=true;
            Slide(shellSlide,-85,0,ms);
            suppressHover=DateTime.Now.AddMilliseconds(450);
            UpdateOverlayVisibility();
        }
        private void FinderKey(KeyEventArgs e){
            if((e.Key==Key.F3 || e.Key==Key.Space && matches.IsKeyboardFocusWithin && !(e.OriginalSource is TextBox)) && Keyboard.Modifiers==ModifierKeys.None){
                var row=matches.SelectedItem as ListBoxItem;
                if(row==null || !(row.Tag is string))return;
                PreviewFile((string)row.Tag);
            }
            else if(e.Key==Key.Escape)CloseFinder(true);
            else if(e.Key==Key.Enter && e.OriginalSource is Button)return;
            else if(e.Key==Key.Enter){
                if(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) || e.OriginalSource == webButton)SearchWeb();
                else UseMatch(Keyboard.Modifiers.HasFlag(ModifierKeys.Control));
            }
            else if(e.Key==Key.Up || e.Key==Key.Down){
                if(matches.Items.Count!=0){
                    matches.SelectedIndex=Math.Max(0,Math.Min(matches.Items.Count-1,matches.SelectedIndex+(e.Key==Key.Up?-1:1)));
                    matches.ScrollIntoView(matches.SelectedItem);
                }
            }else return;
            e.Handled=true;
        }
        private void SearchWeb(){
            string q=queryBox.Text.Trim();
            if(q=="")return;
            finderOrigin=IntPtr.Zero;
            CloseFinder(true);
            OpenPath("https://www.google.com/search?q="+Uri.EscapeDataString(q));
        }
        private void UseMatch(bool reveal){
            var item=matches.SelectedItem as ListBoxItem;
            if(item==null || closingFinder)return;
            var run=item.Tag as Action;
            if(run!=null){run();return;}
            string path=(string)item.Tag;
            if(!File.Exists(path) && !Directory.Exists(path)){FindFiles();return;}
            finderOrigin=IntPtr.Zero;
            CloseFinder(true);
            if(reveal)Safe(L.T("search"),()=>{
                using(Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),
                    "/select,\""+path+"\""){UseShellExecute=false})){}
            });
            else OpenPath(path);
        }
        private async void FindFiles(){
            if(lookup!=null){lookup.Cancel();lookup.Dispose();lookup=null;}
            string text=queryBox.Text.Trim();
            ResultHeight(0);
            matches.Items.Clear();
            webButton.IsEnabled=text.Length>0;
            matches.Tag=L.T("enter.a.full.or.partial.file");
            if(!finding || closingFinder || text.Trim('*',' ')=="")return;
            finderHint.Text=L.T("enter.to.select");
            if(SpecialQuery(text))return;
            finderHint.Text=L.T("enter.to.open.ctrl.enter.to");
            matches.Tag=L.T("searching");
            lookup=new CancellationTokenSource();
            var token=lookup.Token;
            try{
                await Task.Delay(100,token);
                var currency=Currency.Parse(text);
                if(currency!=null){
                    try{
                        var rates=await currency.Fetch(token);
                        token.ThrowIfCancellationRequested();
                        string answer=currency.Convert(rates);
                        if(answer==null){matches.Tag=L.T("rates.no");return;}
                        var hint=L.T(rates.World?"rates.world":"rates.date",rates.Date);
                        if(DateTime.UtcNow-rates.Loaded>=TimeSpan.FromHours(1))hint=L.T("rates.cached")+" · "+hint;
                        Offer(answer,hint,async()=>{
                            if(await WriteClipboard(()=>clipboard.WriteText(answer)))CloseFinder(true);
                        });
                    }catch(Exception){if(!token.IsCancellationRequested)matches.Tag=L.T("rates.fail");}
                    return;
                }
                var apps=testFolders==null?await Task.Run(()=>AppIndex.Find(text,token),token):new string[0];
                token.ThrowIfCancellationRequested();
                string[] roots=testFolders;
                string folder;
                if(FileSearch.Scope(ref text,out folder))roots=new[]{folder};
                var local=Task.Run(()=>FileSearch.Walk(roots??FileSearch.Roots(),text,token),token);
                var index=roots!=null?Task.FromResult(new string[0]):FileSearch.Index(text,token);
                var tasks=new System.Collections.Generic.List<Task<string[]>>{Task.FromResult(apps),local,index};
                var paths=new System.Collections.Generic.List<string>();
                while(tasks.Count>0){
                    var part=await Task.WhenAny(tasks);
                    tasks.Remove(part);
                    token.ThrowIfCancellationRequested();
                    paths.AddRange(await part);
                    if(paths.Count==0)continue;
                    var sorted=await Task.Run(()=>SearchRank.Merge(apps,paths,text,roots!=null),token);
                    token.ThrowIfCancellationRequested();
                    var old=matches.SelectedItem as ListBoxItem;
                    bool first=matches.Items.Count==0,keep=matches.SelectedIndex>0;
                    matches.Items.Clear();
                    foreach(var path in sorted){
                        bool app=apps.Contains(path);
                        string display=app?Path.GetFileNameWithoutExtension(path):Path.GetFileName(path);
                        if(app && display=="powershell")display="Windows PowerShell";
                        if(app && display=="calc")display=L.English?"Calculator":"Калькулятор";
                        var name=Ui.Text(display,13,app?"AccentInk":"Ink",true);
                        var dir=Ui.Text((app?L.T("app"):"")+Path.GetDirectoryName(path),11,"Muted");
                        dir.Margin=new Thickness(0,2,0,0);
                        dir.TextTrimming=name.TextTrimming=TextTrimming.CharacterEllipsis;
                        dir.TextWrapping=name.TextWrapping=TextWrapping.NoWrap;
                        var row=new DockPanel();
                        var show=Ui.IconButton("\uE8B7",L.T("show.in.file.explorer"),()=>{
                            matches.SelectedItem=matches.Items.Cast<ListBoxItem>().FirstOrDefault(hit=>(string)hit.Tag==path);
                            UseMatch(true);
                        });
                        show.Background=Brushes.Transparent;show.Margin=new Thickness(0);
                        DockPanel.SetDock(show,Dock.Right);row.Children.Add(show);
                        row.Children.Add(Ui.Stack(name,dir));
                        var item=new ListBoxItem{Tag=path,ToolTip=path,Content=row};
                        System.Windows.Automation.AutomationProperties.SetName(item,name.Text);
                        matches.Items.Add(item);
                        if(old!=null && (string)old.Tag==path && keep)item.IsSelected=true;
                    }
                    if(matches.SelectedIndex<0 && matches.Items.Count>0)matches.SelectedIndex=0;
                    ResultHeight(matches.Items.Count);
                    if(first)Tween(matches,.3,1,FinderMs());
                }
                matches.Tag=L.T("no.matches");
            }catch(OperationCanceledException){}
            catch(Exception){if(!token.IsCancellationRequested)matches.Tag=L.T("search.unavailable.try.again");}
        }
    }
}
