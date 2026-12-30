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

        private string AccentHex(){
            var hex=accent.Text.Trim();
            if(hex.Length==6)hex="#"+hex;
            return System.Text.RegularExpressions.Regex.IsMatch(hex,"^#[0-9a-fA-F]{6}$")?hex.ToUpperInvariant():null;
        }

        private Panel Palette(){
            var colors=new[]{"#BAAAFF","#9DBBFF","#8BDFFF","#84E7E1","#A2E3CA","#BAE89C",
                "#FFE296","#FFB685","#FF998E","#FFABC6","#EAACFF","#F4F4F6"};
            var palette=new WrapPanel();
            var preview=new Border{Width=34,Height=30,CornerRadius=new CornerRadius(8),Margin=new Thickness(0,0,9,6)};
            var custom=Ui.Stack();
            var field=new ColorField();
            custom.Children.Add(field);
            field.Picked=hex=>accent.Text=hex;
            foreach(var hex in colors){
                var button=Ui.Button(hex,()=>accent.Text=hex);
                button.Padding=new Thickness(0);button.Width=29;button.MinHeight=27;
                button.ToolTip=hex;button.Margin=new Thickness(0,1,5,6);
                button.Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
                button.Foreground=Brushes.Black;button.Content="";
                palette.Children.Add(button);
            }
            Action refresh=()=>{
                string code=AccentHex();if(code==null)return;
                var color=(Color)ColorConverter.ConvertFromString(code);
                preview.Background=new SolidColorBrush(color);
                field.Read(color);
                foreach(Button b in palette.Children)b.Content=string.Equals((string)b.ToolTip,code,StringComparison.OrdinalIgnoreCase)?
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
