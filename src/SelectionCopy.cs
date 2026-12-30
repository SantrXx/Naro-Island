using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace Naro
{
    internal sealed partial class NaroWindow
    {
        private bool copyingSelection;
        private uint selectionRestore;
        private async Task<string> CopySelection(IntPtr target)
        {
            for(int i=0;i<24 && Platform.ModifiersDown();i++)await Task.Delay(25);
            if(quitting || dialogDepth!=0 || Platform.ActiveWindow()!=target || Platform.ModifiersDown())return null;
            var check=Task.Run(()=>ReadSelection(target));
            if(await Task.WhenAny(check,Task.Delay(600))!=check)return null;
            var verified=await check;
            if(!string.IsNullOrEmpty(verified.Text))return verified.Text;
            if(!verified.AllowCopy)return null;
            var snapshot=new Platform.TextClipboard();
            try{
                if(!snapshot.Save(handle) || quitting || dialogDepth!=0)return null;
                copyingSelection=true;
                clipDelay.Stop();
                if(!snapshot.Copy(target))return null;
                for(int i=0;i<36;i++){
                    await Task.Delay(25);
                    if(snapshot.Changed){
                        string text;
                        if(snapshot.Restore(handle,target,out text,out selectionRestore))return text;
                    }
                }
            }finally{
                snapshot.Dispose();
                copyingSelection=false;
                if(settings.Clipboard && snapshot.Changed && selectionRestore!=Platform.GetClipboardSequenceNumber())clipDelay.Start();
            }
            return null;
        }
    }

    internal static partial class Platform
    {
        // Only a plain Unicode string or an empty clipboard can be restored losslessly.
        internal sealed class TextClipboard:IDisposable
        {
            [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr owner);
            [DllImport("user32.dll")] static extern bool CloseClipboard();
            [DllImport("user32.dll")] static extern bool EmptyClipboard();
            [DllImport("user32.dll")] static extern uint EnumClipboardFormats(uint previous);
            [DllImport("user32.dll")] static extern int CountClipboardFormats();
            [DllImport("user32.dll")] static extern IntPtr GetClipboardOwner();
            [DllImport("user32.dll")] static extern IntPtr GetClipboardData(uint format);
            [DllImport("user32.dll")] static extern IntPtr SetClipboardData(uint format,IntPtr data);
            [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags,UIntPtr size);
            [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr memory);
            [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr memory);
            [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr memory);
            [DllImport("kernel32.dll")] static extern UIntPtr GlobalSize(IntPtr memory);
            private uint original;
            private IntPtr saved;
            internal bool Changed{get{return original!=0 && original!=GetClipboardSequenceNumber();}}

            internal bool Save(IntPtr owner)
            {
                if(!OpenClipboard(owner))return false;
                try{
                    int count=CountClipboardFormats();
                    for(uint f=EnumClipboardFormats(0);f!=0;f=EnumClipboardFormats(f)){
                        if(f!=1 && f!=7 && f!=13 && f!=16)return false;
                        count--;
                    }
                    if(count!=0)return false;
                    if(CountClipboardFormats()!=0){
                        var data=GetClipboardData(13);
                        ulong size=GlobalSize(data).ToUInt64();
                        if(size<2 || size>1024*1024)return false;
                        saved=GlobalAlloc(2,(UIntPtr)size);
                        if(saved==IntPtr.Zero)return false;
                        var source=GlobalLock(data);
                        var dest=GlobalLock(saved);
                        try{
                            if(source==IntPtr.Zero || dest==IntPtr.Zero)return false;
                            var bytes=new byte[(int)size];
                            Marshal.Copy(source,bytes,0,bytes.Length);
                            Marshal.Copy(bytes,0,dest,bytes.Length);
                        }finally{GlobalUnlock(saved);GlobalUnlock(data);}
                    }
                    original=GetClipboardSequenceNumber();
                    return original!=0;
                }finally{CloseClipboard();}
            }
            internal bool Copy(IntPtr target)
            {
                var keys=new[]{new KeyInput{Type=1,Virtual=17},new KeyInput{Type=1,Virtual=67},
                    new KeyInput{Type=1,Virtual=67,Flags=2},new KeyInput{Type=1,Virtual=17,Flags=2}};
                return !Changed && !ModifiersDown() && ActiveWindow()==target &&
                    SendInput(4,keys,Marshal.SizeOf(typeof(KeyInput)))==4;
            }

            private uint copied;
            internal bool Restore(IntPtr owner,IntPtr target,out string text,out uint restored)
            {
                text=null;restored=0;
                if(copied==0)copied=GetClipboardSequenceNumber();
                if(!OpenClipboard(owner))return false;
                try{
                    var writer=GetClipboardOwner();
                    if(writer==IntPtr.Zero || OwnerProcess(writer)!=OwnerProcess(target) ||
                        copied!=GetClipboardSequenceNumber())return true;
                    var h=GetClipboardData(13);
                    ulong size=GlobalSize(h).ToUInt64();
                    if(size>=2 && size<=1024*1024){
                        var ptr=GlobalLock(h);
                        if(ptr!=IntPtr.Zero){
                            try{
                                var value=Marshal.PtrToStringUni(ptr,(int)Math.Min(10001UL,size/2));
                                int end=value.IndexOf('\0');
                                if(end>0)text=value.Substring(0,end);
                            }finally{GlobalUnlock(h);}
                        }
                    }
                    // Sequence check and restore share the lock. Never overwrite another writer.
                    if(copied!=GetClipboardSequenceNumber() || !EmptyClipboard()){text=null;return true;}
                    if(saved!=IntPtr.Zero && SetClipboardData(13,saved)!=IntPtr.Zero)saved=IntPtr.Zero;
                    restored=GetClipboardSequenceNumber();
                    return true;
                }finally{CloseClipboard();}
            }
            public void Dispose(){if(saved!=IntPtr.Zero)GlobalFree(saved);}
        }
    }
}
