using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ZXing;
using ZXing.QrCode;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        internal static System.Drawing.Bitmap MakeQr(string text)
        {
            if(string.IsNullOrWhiteSpace(text))throw new ArgumentException(L.T("qr.input"));
            if(Encoding.UTF8.GetByteCount(text)>2300)throw new ArgumentException(L.T("qr.limit"));
            return new BarcodeWriter{Format=BarcodeFormat.QR_CODE,
                Options=new QrCodeEncodingOptions{CharacterSet="UTF-8",Width=720,Height=720,Margin=4,
                    ErrorCorrection=ZXing.QrCode.Internal.ErrorCorrectionLevel.M}}.Write(text);
        }
        private void QrWindow(string initial)
        {
            dialogDepth++;
            try{
                var win=new ToolDialog{Owner=this,Title=L.T("qr.make"),Width=Math.Min(475,SystemParameters.WorkArea.Width*.92),
                    WindowStartupLocation=WindowStartupLocation.CenterScreen,
                    SizeToContent=SizeToContent.Height,MaxHeight=SystemParameters.WorkArea.Height*.94};
                var entry=Ui.Editor(initial??"",L.T("qr.input"),72);
                entry.Tag=L.T("qr.input");
                var image=new Image{Height=Math.Min(360,SystemParameters.WorkArea.Height*.47),Margin=new Thickness(0,6,0,12)};
                RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.NearestNeighbor);
                var state=Ui.Hint("");
                var copy=Ui.Button(L.T("qr.copy"),async ()=>{
                    if(await WriteClipboard(()=>Clipboard.SetImage((BitmapSource)image.Source)))state.Text=L.T("copied.2");
                });
                var save=Ui.Button(L.T("capture.save.png"),()=>{
                    var picker=new Microsoft.Win32.SaveFileDialog{Filter="PNG|*.png",FileName="QR.png",OverwritePrompt=true};
                    if(picker.ShowDialog(win)!=true)return;
                    try{
                        using(var output=File.Create(picker.FileName))SaveShotImage((BitmapSource)image.Source,output);
                        state.Text=L.T("qr.saved");
                    }catch(Exception ex){state.Text=ex.Message;}
                });
                var add=Ui.Button(L.T("files.shelf"),()=>{
                    try{
                        var item=StoreShot(new NotchMessage{Image=(BitmapSource)image.Source});
                        data.Shelf.Insert(0,item);Changed();SaveWorkspace();
                        if(shelfList!=null)shelfList.ItemsSource=data.Shelf.ToArray();
                        state.Text=L.T("on.the.shelf");
                    }catch(Exception ex){state.Text=ex.Message;}
                });
                Action reset=()=>{image.Source=null;copy.IsEnabled=save.IsEnabled=add.IsEnabled=false;state.Text="";};
                Action render=()=>{
                    reset();
                    try{
                        using(var bitmap=MakeQr(entry.Text))image.Source=Capture.ImageFrom(bitmap);
                        copy.IsEnabled=save.IsEnabled=add.IsEnabled=true;
                    }catch(Exception ex){state.Text=ex.Message;}
                };
                entry.TextChanged+=(s,e)=>reset();
                var create=Ui.Primary(L.T("qr.make"),render);
                win.Content=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                    Content=Ui.Card(Ui.Stack(entry,create,state,image,Ui.Row(copy,save,add)))};
                win.PreviewKeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Escape)win.Close();};
                if(!string.IsNullOrWhiteSpace(initial))render();else reset();
                win.Loaded+=(s,e)=>entry.Focus();
                win.ShowDialog();
            }finally{dialogDepth--;}
        }
    }
}
