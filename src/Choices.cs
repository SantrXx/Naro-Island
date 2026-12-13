using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;

namespace Naro
{
    internal sealed partial class PreferencesWindow
    {
        private static Panel Preset(string label,TextBox field,params string[] items){
            string[] values=items.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var menu=new ComboBox{MinHeight=31,Margin=new Thickness(0,0,0,6)};
            AutomationProperties.SetName(menu,label);
            foreach(string item in values)menu.Items.Add(item==""?L.T("default"):item);
            menu.Items.Add(L.T("custom.value"));
            int selected=Array.FindIndex(values,x=>x==field.Text);
            menu.SelectedIndex=selected<0?values.Length:selected;
            field.Visibility=selected<0?Visibility.Visible:Visibility.Collapsed;
            bool setting=false;
            menu.SelectionChanged+=(s,e)=>{
                if(setting)return;
                int index=menu.SelectedIndex;
                if(index<0)return;
                setting=true;
                if(index==values.Length){
                    field.Visibility=Visibility.Visible;
                    field.Dispatcher.BeginInvoke(new Action(()=>{if(field.IsVisible){field.Focus();field.SelectAll();}}));
                }else{field.Text=values[index];field.Visibility=Visibility.Collapsed;}
                setting=false;
            };
            field.TextChanged+=(s,e)=>{
                if(setting || field.IsVisible)return;
                setting=true;
                menu.SelectedIndex=values.Length;
                field.Visibility=Visibility.Visible;
                setting=false;
            };
            var title=Ui.Hint(label);
            title.Margin=new Thickness(0,0,10,5);
            title.VerticalAlignment=VerticalAlignment.Center;
            if(double.IsNaN(field.Width))return Ui.Stack(title,menu,field);
            field.Width=menu.Width=158;
            var options=Ui.Stack(menu,field);
            DockPanel.SetDock(options,Dock.Right);
            var row=new DockPanel();
            row.Children.Add(options);row.Children.Add(title);
            return row;
        }

        private Panel Palette(){
            var colors=new[]{"#BAAAFF","#9DBBFF","#8BDFFF","#84E7E1","#A2E3CA","#BAE89C",
                "#FFE296","#FFB685","#FF998E","#FFABC6","#EAACFF","#F4F4F6"};
            var palette=new WrapPanel();
            var preview=new Border{Width=34,Height=30,CornerRadius=new CornerRadius(8),Margin=new Thickness(0,0,9,6)};
            var custom=Ui.Stack();
            var channels=new Slider[3];
            bool syncing=false;
            for(int i=0;i<3;i++){
                var slider=channels[i]=new Slider{Minimum=0,Maximum=255,IsSnapToTickEnabled=true,TickFrequency=1,IsMoveToPointEnabled=true};
                string name=new[]{L.T("red"),L.T("green"),L.T("blue")}[i];
                AutomationProperties.SetName(slider,name);
                var title=Ui.Text(name,12,"Muted");title.Width=75;
                var value=Ui.Text("",12);value.Width=32;value.TextAlignment=TextAlignment.Right;
                var track=new DockPanel{Margin=new Thickness(0,3,0,5)};
                DockPanel.SetDock(value,Dock.Right);
                track.Children.Add(value);track.Children.Add(title);track.Children.Add(slider);
                custom.Children.Add(track);
                slider.ValueChanged+=(s,e)=>{
                    value.Text=slider.Value.ToString("0");
                    if(!syncing)accent.Text="#"+string.Concat(channels.Select(c=>((int)c.Value).ToString("X2")));
                };
                value.Text="0";
            }
            foreach(var hex in colors){
                var button=Ui.Button(hex,()=>accent.Text=hex);
                button.Padding=new Thickness(0);button.Width=34;button.MinHeight=31;
                button.ToolTip=hex;button.Margin=new Thickness(0,1,5,6);
                button.Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
                button.Foreground=Brushes.Black;button.Content="";
                palette.Children.Add(button);
            }
            Action refresh=()=>{
                if(!System.Text.RegularExpressions.Regex.IsMatch(accent.Text,@"^#[0-9a-fA-F]{6}$"))return;
                var color=(Color)ColorConverter.ConvertFromString(accent.Text);
                preview.Background=new SolidColorBrush(NaroWindow.VisibleAccent(color));
                syncing=true;
                channels[0].Value=color.R;channels[1].Value=color.G;channels[2].Value=color.B;
                syncing=false;
                foreach(Button b in palette.Children)b.Content=string.Equals((string)b.ToolTip,accent.Text,StringComparison.OrdinalIgnoreCase)?
                    new TextBlock{Text="✓",Foreground=Brushes.Black,FontWeight=FontWeights.Bold}:null;
            };
            accent.TextChanged+=(s,e)=>refresh();
            refresh();
            custom.Visibility=Visibility.Collapsed;
            var change=Ui.Button(L.T("custom.color"),()=>custom.Visibility=custom.IsVisible?Visibility.Collapsed:Visibility.Visible);
            custom.Children.Add(Ui.Row(preview,accent,Ui.Hint(L.T("hex.automatic.contrast.on.black"))));
            var label=Ui.Text(L.T("accent.color"),13);label.Margin=new Thickness(0,7,0,5);
            var header=new DockPanel();DockPanel.SetDock(change,Dock.Right);header.Children.Add(change);header.Children.Add(label);
            return Ui.Stack(header,palette,custom);
        }
    }
}
