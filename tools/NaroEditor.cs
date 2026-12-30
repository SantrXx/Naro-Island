// GPL-3.0-only. Uses the public ShareX.ImageEditor 22.5.0 API.
// The host runs only in the optional self-contained editor directory.
using System;
using System.IO;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;
using ShareX.AvaloniaUI.Theming;
using ShareX.ImageEditor.Integration;
using ShareX.ImageEditor.Presentation.ViewModels;
using ShareX.ImageEditor.Presentation.Views;

public sealed class NaroEditor : Application
{
    static string path;
    static bool check;
    static string destination;
    static int status;
    [STAThread]
    public static int Main(string[] args)
    {
        try{
            if(args.Length<3 || !File.Exists(args[0]))return 2;
            path=Path.GetFullPath(args[0]);
            CultureInfo.CurrentUICulture=CultureInfo.GetCultureInfo(args[1]=="ru"?"ru-RU":"en-US");
            destination=Path.GetFullPath(args[2]);
            check=args.Length==4 && args[3]=="--check";
            AppBuilder.Configure<NaroEditor>().UsePlatformDetect().WithInterFont().StartWithClassicDesktopLifetime(args);
            return status;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
    public override void Initialize()
    {
        var root=new Uri("avares://ShareX.Avalonia/Theming/");
        Resources.MergedDictionaries.Add(new ResourceInclude(root){Source=new Uri(root,"ShareXTheme.axaml")});
        Styles.Add(new FluentTheme());
        Styles.Add(new StyleInclude(root){Source=new Uri(root,"ControlStyles.axaml")});
        Styles.Add(new StyleInclude(root){Source=new Uri(root,"ToolStyles.axaml")});
        Styles.Add(new StyleInclude(root){Source=new Uri("avares://ShareX.ImageEditor/Presentation/Theming/EditorStyles.axaml")});
    }
    public override void OnFrameworkInitializationCompleted()
    {
        ThemeManager.Configure(new ApplicationThemeOptions());
        var desktop=(IClassicDesktopStyleApplicationLifetime)ApplicationLifetime;
        var options=new ImageEditorOptions();
        if(check)options.ShowExitConfirmation=false;
        var window=new EditorWindow(options);
        desktop.MainWindow=window;
        var vm=(MainViewModel)window.DataContext;
        vm.ShowFileMenu=true;
        vm.ShowTaskButtons=false;
        vm.UseContinueWorkflow=false;
        vm.ShowBottomToolbar=true;
        vm.ShowStartScreen=false;
        window.LoadImage(path);
        bool ru=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="ru";
        var export=new Button{Content=ru?"Вернуть в Naro · плоский PNG":"Return to Naro · flattened PNG",Margin=new Thickness(8)};
        var note=new TextBlock{Text=ru?"Секретные данные закройте непрозрачной заливкой.":"Cover sensitive data with an opaque fill.",VerticalAlignment=Avalonia.Layout.VerticalAlignment.Center};
        var bar=new StackPanel{Orientation=Avalonia.Layout.Orientation.Horizontal};
        bar.Children.Add(export);bar.Children.Add(note);
        var body=(Control)window.Content;
        window.Content=null;
        var panel=new DockPanel();
        DockPanel.SetDock(bar,Dock.Bottom);panel.Children.Add(bar);panel.Children.Add(body);window.Content=panel;
        Action save=()=>{
            try{
                using(var bitmap=window.GetResultBitmap()){
                    if(bitmap==null)throw new IOException(ru?"Нет изображения":"No image");
                    using(var stream=File.Open(destination,FileMode.CreateNew,FileAccess.Write)){
                        if(!bitmap.Encode(stream,SkiaSharp.SKEncodedImageFormat.Png,100))throw new IOException("PNG");
                    }
                    Console.WriteLine("PNG "+bitmap.Width+"x"+bitmap.Height);
                }
                options.ShowExitConfirmation=false;
                desktop.Shutdown();
            }catch(Exception e){
                note.Text=e.Message;
                if(check){Console.Error.WriteLine(e);status=1;desktop.Shutdown();}
            }
        };
        export.Click+=(s,e)=>save();
        if(check)window.Opened+=(s,e)=>Avalonia.Threading.Dispatcher.UIThread.Post(save,Avalonia.Threading.DispatcherPriority.ApplicationIdle);
        base.OnFrameworkInitializationCompleted();
    }
}
