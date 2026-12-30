using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace Naro {
    internal sealed partial class NaroWindow {
        StackPanel shotTools;
        Button shotShelf, shotPin;
        bool shotBusy, pinningShot;
        void MakeShotActions(DockPanel row){
            shotTools=new StackPanel{Orientation=Orientation.Horizontal,Visibility=Visibility.Collapsed,VerticalAlignment=VerticalAlignment.Center};
            shotTools.Children.Add(Small("\uE8C1",L.T("copy.text.from.screenshot"),()=>ProcessShot("ocr")));
            shotTools.Children.Add(Small("\uED14",L.T("read.qr.code"),()=>ProcessShot("qr")));
            ((Button)shotTools.Children[0]).Content=Surface.Glyph("ocr","Ink",17);
            ((Button)shotTools.Children[1]).Content=Surface.Glyph("qr","Ink",16);
            shotShelf=Small("\uE710",L.T("add.screenshot.to.the.shelf"),()=>ProcessShot("shelf"));
            shotShelf.Content=Surface.Glyph("shelf","Ink",17);
            shotTools.Children.Add(shotShelf);
            shotPin = Small("\uE718", L.T("screenshot.pin"), async () =>
            {
                var item = activeNotice;
                if (item == null || !item.AreaShot || dismissingNotice || shotBusy) return;
                await PinScreenshot(item.Image, item.FilePath, item);
            });
            shotPin.Content=Surface.Glyph("pin","Ink",16);
            shotTools.Children.Add(shotPin);
            DockPanel.SetDock(shotTools,Dock.Right);
            row.Children.Add(shotTools);
        }
        static void SaveShotImage(BitmapSource image,Stream stream){
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));png.Save(stream);
        }
        static async Task<string> ReadShot(NotchMessage item,bool qr,string language){
            using(var buffer=new MemoryStream()){
                if(item.Image!=null){SaveShotImage(item.Image,buffer);buffer.Position=0;}
                using(var bitmap=item.Image!=null?new System.Drawing.Bitmap(buffer):new System.Drawing.Bitmap(item.FilePath)){
                    return qr?Capture.ReadQr(bitmap):await Capture.Recognize(bitmap,language);
                }
            }
        }
        ShelfItem StoreShot(NotchMessage item){
            if(File.Exists(item.FilePath) || item.Image==null)return shelf.Add(item.FilePath);
            string staging=store.FileAt(L.T("screenshot.2")+DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff")+".png");
            bool created=false;
            try{
                using(var file=File.Open(staging,FileMode.CreateNew,FileAccess.Write))
                {
                    created=true;
                    SaveShotImage(item.Image,file);
                }
                return shelf.Add(staging);
            }finally{if(created)File.Delete(staging);}
        }
        private async Task PinScreenshot(BitmapSource image, string path, NotchMessage notice = null)
        {
            if (image == null || pinningShot || quitting) return;
            pinningShot = true;
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    if (ReferenceEquals(captureImage, image) && File.Exists(capturePath)) path = capturePath;
                    else
                    {
                        path = store.MediaPath(settings, L.T("snapshot"), ".png",settings.ShotFolder);
                        var target = path;
                        await Task.Run(() =>
                        {
                            using (var stream = File.Open(target, FileMode.CreateNew, FileAccess.Write))
                                SaveShotImage(image, stream);
                        });
                    }
                }
                if (ReferenceEquals(captureImage, image)) Result(path, path, image, true);
                if (notice != null) notice.FilePath = path;
                if (quitting) return;
                if (!testMode) await WriteClipboard(() => Clipboard.SetImage(image));
                if (quitting) return;
                var pinned = new PinnedShotWindow(image, settings.Animate, async () =>
                {
                    if (!testMode && await WriteClipboard(() => Clipboard.SetImage(image)))
                        SetStatus(L.T("screenshot.copied.to.the.clipboard"));
                });
                pinned.Show();
                if (notice != null && activeNotice == notice) DismissNotice();
            }
            catch (Exception error) { Tell(L.T("screenshot.pin"), error.Message, true); }
            finally { pinningShot = false; }
        }

        async void ProcessShot(string action){
            var item=activeNotice;
            if(shotBusy || item==null || item.Kind!="screenshot" || dismissingNotice)return;
            shotBusy=true;shotTools.IsEnabled=false;
            noticeText.Text=action=="shelf"?L.T("copying"):L.T("recognizing");
            try{
                if(action=="shelf"){
                    var file=await Task.Run(()=>StoreShot(item));
                    data.Shelf.Insert(0,file);Changed();SaveWorkspace();
                    if(shelfList!=null)shelfList.ItemsSource=data.Shelf.ToArray();
                    item.Stored=true;item.Text=L.T("on.the.shelf");
                }else{
                    bool qr=action=="qr";string language=settings.OcrLanguage;
                    string result=await Task.Run(()=>ReadShot(item,qr,language));
                    if(string.IsNullOrWhiteSpace(result))item.Text=qr?L.T("no.qr.code.found"):L.T("no.text.found");
                    else{
                        Result(result,null);
                        item.Result = new WeakReference<CaptureItem>(captures[0]);
                        Uri link;
                        if(qr && WebLink(result,out link)){OpenPath(link.AbsoluteUri);item.Text=L.T("link.opened");}
                        else item.Text=await WriteClipboard(()=>clipboard.WriteText(result))?L.T("copied.2"):L.T("see.capture");
                    }
                }
            }catch(Exception e){item.Text=e.Message;}
            finally{
                shotBusy=false;shotTools.IsEnabled=true;
                if(activeNotice==item){
                    shotShelf.IsEnabled=!item.Stored;
                    noticeText.Text=item.Text;noticeText.ToolTip=item.Text;
                    hideNoticeAt=DateTime.Now.AddSeconds(Math.Max(3,settings.NoticeSeconds));
                }
            }
        }
    }
}
