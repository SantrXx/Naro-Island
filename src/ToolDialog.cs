using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private Window ToolWindow(string title)
        {
            return new ToolDialog{Title=title,Owner=this,Width=460,MaxHeight=SystemParameters.WorkArea.Height*.88,
                WindowStartupLocation=WindowStartupLocation.CenterScreen,SizeToContent=SizeToContent.Height,
                ShowInTaskbar=false,Topmost=true};
        }
    }

    internal sealed class ToolDialog : Window
    {
        internal bool Viewer;
        internal ToolDialog()
        {
            WindowStyle=WindowStyle.None;
            ResizeMode=ResizeMode.NoResize;
            AllowsTransparency=true;
            Background=Brushes.Transparent;
            Template=(ControlTemplate)Application.Current.FindResource("ToolDialog");
            MaxHeight=SystemParameters.WorkArea.Height*.94;
            MaxWidth=SystemParameters.WorkArea.Width*.96;
        }
        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            var close=(Button)GetTemplateChild("Dismiss");
            close.ToolTip=L.T("close");
            System.Windows.Automation.AutomationProperties.SetName(close,L.T("close"));
            close.Click+=(s,e)=>Close();
            var header=(FrameworkElement)GetTemplateChild("Heading");
            var grow=(Button)GetTemplateChild("Grow");
            Rect saved=Rect.Empty;
            Action maximize=()=>{
                if(!saved.IsEmpty){
                    Left=saved.Left;Top=saved.Top;Width=saved.Width;Height=saved.Height;
                    saved=Rect.Empty;grow.Content="□";return;
                }
                var bounds=System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle).WorkingArea;
                var scale=PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice;
                saved=new Rect(Left,Top,ActualWidth,ActualHeight);
                MaxWidth=double.PositiveInfinity;MaxHeight=double.PositiveInfinity;
                Width=bounds.Width*scale.M11;Height=bounds.Height*scale.M22;
                Left=bounds.Left*scale.M11;Top=bounds.Top*scale.M22;grow.Content="❐";
            };
            if(Viewer){
                var grip=(System.Windows.Controls.Primitives.Thumb)GetTemplateChild("ViewGrip");
                grip.Visibility=Visibility.Visible;
                grip.DragDelta+=(s,e)=>{
                    if(!saved.IsEmpty)return;
                    Width=Math.Max(MinWidth,Math.Min(MaxWidth,ActualWidth+e.HorizontalChange));
                    Height=Math.Max(MinHeight,Math.Min(MaxHeight,ActualHeight+e.VerticalChange));
                };
                grow.Visibility=Visibility.Visible;grow.ToolTip=L.T("view.max");
                grow.Click+=(s,e)=>maximize();
            }
            header.MouseLeftButtonDown+=(s,e)=>{
                if(Viewer && e.ClickCount==2)maximize();
                else if(saved.IsEmpty && e.ButtonState==MouseButtonState.Pressed)DragMove();
            };
            if(SizeToContent==SizeToContent.Manual)
                ((ScrollViewer)GetTemplateChild("Body")).VerticalScrollBarVisibility=ScrollBarVisibility.Disabled;
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if(!e.Handled && e.Key==Key.Escape){e.Handled=true;Close();}
        }
    }
}
