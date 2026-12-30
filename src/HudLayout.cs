using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Naro
{
    public sealed class HudLayout
    {
        public string Screen {get;set;}
        public int Corner {get;set;}
        public int Inset {get;set;}
        public int Opacity {get;set;}
        public int Seconds {get;set;}
        public string Font {get;set;}
        public string Ink {get;set;}
        public bool Shadow {get;set;}
        public string Order {get;set;}
        public bool Row {get;set;}
        public int Size {get;set;}
        public int Mask {get;set;}
        public HudLayout(){Inset=12;Opacity=100;Seconds=1;Order="01234";Font="Consolas";Size=14;Mask=31;}
        internal static HudLayout General(Settings s)
        {
            var result=(HudLayout)(s.Layout??new HudLayout()).MemberwiseClone();
            result.Mask=s.HudMask;result.Size=s.HudSize;result.Row=s.HudRow;
            return result;
        }
        internal static HudLayout Resolve(Settings settings,HudLayout general,string app)
        {
            HudLayout profile;
            if(app==null || settings.AppLayouts==null || !settings.AppLayouts.TryGetValue(app.ToLowerInvariant()+".exe",out profile) || profile==null)
                return general;
            return profile;
        }
        internal static readonly string[] Names={"FPS","ICMP","CPU","GPU","RAM"};
        internal IEnumerable<int> Indices()
        {
            return ((Order??"")+"01234").Where(c=>c>='0' && c<='4').Distinct().Select(c=>c-'0').Where(i=>(Mask&(1<<i))!=0);
        }
        internal void Style(TextBlock number)
        {
            number.FontFamily=new FontFamily((Font??"Consolas")+", Segoe UI");
            if(!string.IsNullOrEmpty(Ink))number.Foreground=new SolidColorBrush((Color)ColorConverter.ConvertFromString(Ink));
        }
        internal Border Back(StackPanel content)
        {
            if(Shadow)content.Effect=new DropShadowEffect{Color=Colors.Black,BlurRadius=3,ShadowDepth=1};
            return new Border{Child=content,Background=new SolidColorBrush(Color.FromArgb((byte)(Math.Max(0,Math.Min(100,Opacity))*255/100),0,0,0)),
                CornerRadius=new CornerRadius(8),Padding=new Thickness(5,4,5,4),HorizontalAlignment=HorizontalAlignment.Left};
        }
    }

    internal static class HudSensors
    {
        internal static Dictionary<string,string> Read(string[] chosen)
        {
            var result=new Dictionary<string,string>();
            if(chosen!=null && chosen.Length==0)return result;
            var module=new EnginePackage("sensors");
            if(module.Ready)return SensorPackage.Read(module.At("NaroSensors.exe"),chosen);
            if(module.Installed)return result;
            try{
                string clause=chosen==null?"SensorType='Temperature' OR SensorType='Fan'":
                    string.Join(" OR ",chosen.Where(x=>!string.IsNullOrEmpty(x) && x.All(c=>char.IsLetterOrDigit(c) || "/_-.".Contains(c))).Select(id=>"Identifier='"+id+"'"));
                if(clause.Length==0)return result;
                using(var query=new ManagementObjectSearcher(@"root\LibreHardwareMonitor","SELECT Identifier, Name, SensorType, Value FROM Sensor WHERE "+clause)){
                    query.Options.Timeout=TimeSpan.FromSeconds(3);
                    using(var rows=query.Get())foreach(ManagementObject row in rows)using(row){
                        string key=(string)row["Identifier"];
                        if(chosen==null)result[key]=row["Name"]+" · "+key;
                        else if(row["Value"]!=null){
                            double value=Convert.ToDouble(row["Value"]);
                            if(!double.IsInfinity(value) && !double.IsNaN(value))result[key]=value.ToString("0.#")+" "+
                                ((string)row["SensorType"]=="Fan"?L.T("hud.rpm"):"°C");
                        }
                    }
                }
            }catch(ManagementException){}catch(UnauthorizedAccessException){}catch(System.Runtime.InteropServices.COMException){}
            return result;
        }
    }

    internal sealed partial class PreferencesWindow
    {
        private Func<HudLayout> readLayout;
        private Dictionary<string,HudLayout> appLayouts;
        private readonly Dictionary<string,CheckBox> sensorChoices=new Dictionary<string,CheckBox>();
        private UIElement LayoutOptions(Settings s)
        {
            var screen=Screens(null,L.T("hud.screen"));
            var corner=new ComboBox{ItemsSource=new[]{"↖","↗","↙","↘"}};
            var order=new ComboBox{ItemsSource=new[]{"FPS · ICMP · CPU · GPU · RAM","ICMP · FPS · GPU · CPU · RAM","GPU · CPU · RAM · FPS · ICMP","CPU · GPU · RAM · ICMP · FPS"}};
            var codes=new[]{"01234","10324","32401","23410"};
            var font=new ComboBox{ItemsSource=new[]{"Consolas","Segoe UI","Arial","Courier New"}};
            var color=new ComboBox{ItemsSource=new[]{"—","#FFFFFF","#8EFF9D","#FFD280","#8CDAFF","#FF8888"}};
            var inset=Number(12,L.T("hud.margin"));
            var opacity=new Slider{Minimum=0,Maximum=100,TickFrequency=1,IsSnapToTickEnabled=true};
            var period=new ComboBox{ItemsSource=new[]{1,2,3,5}};
            var shadow=Check(L.T("hud.shadow"),false);
            var preview=new ContentControl();
            readLayout=()=>{
                int offset;
                if(!int.TryParse(inset.Text,out offset))offset=12;
                var layout=new HudLayout{Size=(int)(hudSize.SelectedItem??14),Row=hudRow.IsChecked==true,
                    Screen=screen.SelectedItem==null?null:((ScreenChoice)screen.SelectedItem).Name,
                    Order=codes[Math.Max(0,order.SelectedIndex)],Corner=corner.SelectedIndex,
                    Inset=offset,Opacity=(int)opacity.Value,Font=(string)font.SelectedItem,Ink=color.SelectedIndex<=0?null:(string)color.SelectedItem,
                    Seconds=(int)(period.SelectedItem??1),Shadow=shadow.IsChecked==true,Mask=0};
                for(int i=0;i<5;i++)if(channels[i].IsChecked==true)layout.Mask|=1<<i;
                return layout;
            };
            bool changing=false;
            Action draw=()=>{
                if(changing)return;
                var style=readLayout();
                var panel=new StackPanel{Orientation=style.Row?Orientation.Horizontal:Orientation.Vertical};
                foreach(int i in style.Indices()){
                    var item=Ui.Text(HudLayout.Names[i]+" —  ",style.Size,"Ink",true);style.Style(item);panel.Children.Add(item);
                }
                preview.Content=style.Back(panel);
            };
            Action<HudLayout> load=layout=>{
                changing=true;
                screen.SelectedItem=screen.Items.Cast<ScreenChoice>().FirstOrDefault(c=>c.Name==layout.Screen)??screen.Items[0];
                corner.SelectedIndex=layout.Corner;order.SelectedIndex=Math.Max(0,Array.IndexOf(codes,layout.Order));
                font.SelectedItem=layout.Font;color.SelectedItem=layout.Ink??"—";period.SelectedItem=layout.Seconds;
                opacity.Value=layout.Opacity;shadow.IsChecked=layout.Shadow;inset.Text=layout.Inset.ToString();
                hudRow.IsChecked=layout.Row;hudSize.SelectedItem=layout.Size;
                for(int i=0;i<5;i++)channels[i].IsChecked=(layout.Mask&(1<<i))!=0;
                changing=false;draw();
            };
            foreach(var combo in new[]{order,font,color,hudSize})combo.SelectionChanged+=(o,e)=>draw();
            foreach(var c in channels.Concat(new[]{hudRow,shadow})){c.Checked+=(o,e)=>draw();c.Unchecked+=(o,e)=>draw();}
            opacity.ValueChanged+=(o,e)=>draw();
            var general=HudLayout.General(s);load(general);
            appLayouts=new Dictionary<string,HudLayout>(s.AppLayouts??new Dictionary<string,HudLayout>(),StringComparer.OrdinalIgnoreCase);
            var profiles=new ComboBox();
            var exe=Ui.Entry("",L.T("hud.exe"));
            var error=Ui.Hint("");
            string current="";
            Action refresh=()=>{profiles.ItemsSource=new[]{L.T("hud.all")}.Concat(appLayouts.Keys.OrderBy(x=>x)).ToArray();profiles.SelectedIndex=0;};
            refresh();
            Action saveCurrent=()=>{
                var edited=readLayout();
                if(current=="")general=edited;else appLayouts[current]=edited;
            };
            profiles.SelectionChanged+=(o,e)=>{
                if(profiles.SelectedIndex<0)return;
                saveCurrent();
                current=profiles.SelectedIndex==0?"":(string)profiles.SelectedItem;
                load(current==""?general:appLayouts[current]);exe.Text=current;
            };
            var readEditor=readLayout;
            var remember=Ui.Button(L.T("hud.apply"),()=>{
                string name=exe.Text.Trim().ToLowerInvariant();
                if(!name.EndsWith(".exe") || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || name.Length<=4){
                    error.Text=L.T("hud.exe");return;
                }
                error.Text="";appLayouts[name]=readEditor();refresh();profiles.SelectedItem=name;
            });
            var delete=Ui.Button(L.T("delete"),()=>{
                if(current=="")return;
                var old=current;profiles.SelectedIndex=0;appLayouts.Remove(old);refresh();
            });
            getGeneralLayout=()=>{
                Range(inset,0,1000,L.T("hud.margin"));saveCurrent();
                if(appLayouts.Values.Concat(new[]{general}).Any(a=>a.Mask==0 && hudOn.IsChecked==true)){
                    ShowCategory("overlay");throw new ArgumentException(L.T("select.at.least.one.metric"));
                }
                return general;
            };
            var listed=new StackPanel();var info=Ui.Hint("");
            Action<string,string,bool> add=(id,name,on)=>{
                if(sensorChoices.ContainsKey(id))return;
                var choice=Check(name,on);sensorChoices.Add(id,choice);listed.Children.Add(choice);
            };
            foreach(var pair in s.HudSensors??new Dictionary<string,string>())add(pair.Key,pair.Value,true);
            var find=Ui.Button(L.T("hud.sensors"),()=>{});
            find.Click+=async (o,e)=>{
                find.IsEnabled=false;
                try{
                    var found=await Task.Run(()=>HudSensors.Read(null));
                    info.Text=found.Count==0?L.T("hud.nosensor"):"";
                    foreach(var pair in found)add(pair.Key,pair.Value,false);
                }catch(Exception ex){info.Text=ex.Message;}finally{find.IsEnabled=true;}
            };
            return Ui.Stack(Field(L.T("hud.profiles"),profiles),Field(L.T("hud.exe"),exe),Ui.Row(remember,delete),error,
                Ui.Row(Ui.Button(L.T("hud.compact"),()=>{var a=readLayout();a.Size=12;a.Row=true;a.Mask=3;load(a);}),
                    Ui.Button(L.T("hud.full"),()=>{var a=readLayout();a.Size=16;a.Row=false;a.Mask=31;load(a);})),
                Field(L.T("hud.preview"),new Viewbox{Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=HorizontalAlignment.Left,Child=preview}),
                Field(L.T("hud.screen"),screen),Field(L.T("hud.corner"),corner),Field(L.T("hud.margin"),inset),
                Field(L.T("hud.order"),order),Field(L.T("hud.font"),font),Field(L.T("accent.color"),color),
                shadow,Field(L.T("hud.opacity"),opacity),Field(L.T("hud.period"),period),find,info,listed);
        }
        private Func<HudLayout> getGeneralLayout;
    }
}
