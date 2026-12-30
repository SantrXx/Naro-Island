using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private readonly Border guide=new Border{Visibility=Visibility.Collapsed,Margin=new Thickness(0,0,0,4)};
        private int tour=-2;
        private void Tour(int step)
        {
            string[] pages={"home","capture","capture","work","work","work","work","work","system"};
            string[] sections={null,null,null,"clipboard","shelf","notes","time","tools","controls"};
            string[] title={"overview","capture","dictation","clipboard.3","shelf","notes","time","tools","system"};
            if(step==-2 || step>=pages.Length){
                guide.Child=null;guide.Visibility=Visibility.Collapsed;tour=-2;
                Safe("Naro",()=>File.WriteAllText(store.FileAt("tour-v1.done"),"1"));
                manualOpenUntil=DateTime.Now.AddSeconds(3);return;
            }
            tour=step;
            int page=Math.Max(0,step);
            Navigate(pages[page],sections[page],true);
            var heading=Ui.Text(step<0?L.T("tour.title"):(page+1)+" / "+pages.Length+"   ·   "+L.T(title[page]),14,"AccentInk",true);
            var help=Ui.Hint(step<0?L.T("tour.intro"):step==7?L.T("tour.7",KeyLabel("search")):L.T(string.Concat("tour.",step)));
            help.TextWrapping=TextWrapping.Wrap;
            var actions=Ui.Row(Ui.Primary(L.T(step<0?"tour.start":step==pages.Length-1?"tour.end":"tour.next"),()=>Tour(step+1)));
            if(step>0)actions.Children.Add(Ui.Button(L.T("tour.back"),()=>Tour(step-1)));
            if(step==2)actions.Children.Add(Ui.Button(L.T("tour.try"),()=>QrWindow("Naro")));
            if(step==4)actions.Children.Add(Ui.Button(L.T("tour.view"),ChoosePreview));
            if(step<pages.Length-1)actions.Children.Add(Ui.Button(L.T("tour.exit"),()=>Tour(-2)));
            guide.Child=Ui.Card(Ui.Stack(heading,help,actions),11);
            guide.Visibility=Visibility.Visible;
            content.ScrollToTop();
        }
    }
}
