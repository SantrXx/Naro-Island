using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private Panel timerPicker;
        private ComboBox TimePart(int count,string name){
            var box=new ComboBox{ItemsSource=Enumerable.Range(0,count).Select(i=>i.ToString("00")).ToArray(),
                Width=57,MinHeight=32,Margin=new Thickness(0,0,4,5),ToolTip=name};
            AutomationProperties.SetName(box,name);
            box.DropDownOpened+=(s,e)=>dialogDepth++;
            box.DropDownClosed+=(s,e)=>dialogDepth--;
            return box;
        }
        private UIElement DurationPicker(TextBox state){
            var hours=TimePart(25,L.T("timer.hours"));
            var min=TimePart(60,L.T("timer.minutes"));
            var sec=TimePart(60,L.T("timer.seconds"));
            if(settings.Width<500){
                foreach(var field in new[]{hours,min,sec}){
                    field.Width=52;field.FontSize=12;
                    field.Margin=new Thickness(0,0,2,5);
                }
            }
            state.Visibility=Visibility.Collapsed;
            bool updating=false;
            Action sync=()=>{
                TimeSpan span;
                if(updating || !ReadDuration(state.Text,out span))return;
                updating=true;
                hours.SelectedIndex=(int)span.TotalHours;
                min.SelectedIndex=span.Minutes;
                sec.SelectedIndex=span.Seconds;
                min.IsEnabled=sec.IsEnabled=hours.SelectedIndex<24;
                updating=false;
            };
            sync();
            state.TextChanged+=(s,e)=>sync();
            foreach(var box in new[]{hours,min,sec})box.SelectionChanged+=(s,e)=>{
                if(updating)return;
                updating=true;
                if(hours.SelectedIndex==24)min.SelectedIndex=sec.SelectedIndex=0;
                min.IsEnabled=sec.IsEnabled=hours.SelectedIndex<24;
                state.Text=(hours.SelectedIndex*60+min.SelectedIndex).ToString("00")+":"+sec.SelectedIndex.ToString("00");
                updating=false;
                TimeSpan chosen;
                timerLabel.Text=ReadDuration(state.Text,out chosen)?ClockText(chosen,false):"00:00";
            };
            return timerPicker=Ui.Row(Ui.Stack(Ui.Hint(L.T("clock")),hours),Ui.Stack(Ui.Hint(L.T("min.3")),min),Ui.Stack(Ui.Hint(L.T("sec")),sec),state);
        }
        private UIElement DatePickerRow(TextBox state){
            var hours=TimePart(24,L.T("reminder.hours"));
            var minutes=TimePart(60,L.T("reminder.minutes"));
            state.Visibility=Visibility.Collapsed;
            var date=Ui.Button(L.T("today"),()=>{});
            AutomationProperties.SetName(date,L.T("calendar"));
            date.Width=154;
            var popup=new Popup{PlacementTarget=date,Placement=PlacementMode.Bottom,AllowsTransparency=true,
                StaysOpen=false,PopupAnimation=settings.Animate?PopupAnimation.Fade:PopupAnimation.None};
            var month=Ui.Text("",14,"Ink",true);
            month.Width=158;month.TextAlignment=TextAlignment.Center;
            month.Margin=new Thickness(0,7,0,0);
            var days=new UniformGrid{Columns=7,Width=252};
            var ru=L.Culture;
            DateTime chosen=DateTime.Today,shown=DateTime.Today;
            bool updating=false;
            Action write=()=>{
                if(!updating)state.Text=chosen.Date.AddHours(hours.SelectedIndex).AddMinutes(minutes.SelectedIndex).ToString("dd.MM.yyyy HH:mm",CultureInfo.InvariantCulture);
            };
            Action sync=()=>{
                DateTime value;
                if(!DateTime.TryParseExact(state.Text,"dd.MM.yyyy HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out value))return;
                updating=true;
                chosen=value.Date;
                date.Content=chosen==DateTime.Today?L.T("today"):chosen==DateTime.Today.AddDays(1)?L.T("tomorrow"):chosen.ToString("d MMM yyyy",ru);
                date.ToolTip=chosen.ToLongDateString();
                hours.SelectedIndex=value.Hour;minutes.SelectedIndex=value.Minute;
                updating=false;
            };
            sync();state.TextChanged+=(s,e)=>sync();
            hours.SelectionChanged+=(s,e)=>write();minutes.SelectionChanged+=(s,e)=>write();
            Action draw=()=>{
                month.Text=shown.ToString("MMMM yyyy",ru);
                days.Children.Clear();
                foreach(string day in new[]{L.T("mon"),L.T("tue"),L.T("wed"),L.T("thu"),L.T("fri"),L.T("sat"),L.T("sun")}){
                    var tag=Ui.Text(day,11,"Muted");tag.TextAlignment=TextAlignment.Center;days.Children.Add(tag);
                }
                int offset=((int)shown.DayOfWeek+6)%7;
                for(int i=0;i<offset;i++)days.Children.Add(new Border());
                for(int i=0;i<DateTime.DaysInMonth(shown.Year,shown.Month);i++){
                    var value=shown.AddDays(i);
                    var day=Ui.Button(value.Day.ToString(),()=>{chosen=value;write();popup.IsOpen=false;},value==chosen);
                    day.Padding=new Thickness(0);day.Margin=new Thickness(2);day.MinHeight=29;
                    day.IsEnabled=value>=DateTime.Today;
                    if(!day.IsEnabled)day.Opacity=.3;
                    days.Children.Add(day);
                }
            };
            var back=Ui.IconButton("\uE76B",L.T("previous.month"),()=>{if(shown>new DateTime(DateTime.Today.Year,DateTime.Today.Month,1))shown=shown.AddMonths(-1);draw();});
            var next=Ui.IconButton("\uE76C",L.T("next.month"),()=>{if(shown.Year<9999)shown=shown.AddMonths(1);draw();});
            popup.Child=new Border{Child=Ui.Stack(Ui.Row(back,month,next),days),Background=Ui.Brush("Card"),CornerRadius=new CornerRadius(12),Padding=new Thickness(12)};
            popup.Opened+=(s,e)=>dialogDepth++;
            popup.Closed+=(s,e)=>dialogDepth--;
            date.Click+=(s,e)=>{shown=new DateTime(chosen.Year,chosen.Month,1);draw();popup.IsOpen=true;};
            var colon=Ui.Text(":",14);colon.Margin=new Thickness(0,5,4,0);
            return Ui.Row(date,hours,colon,minutes,state,popup);
        }
    }
}
