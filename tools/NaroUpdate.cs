using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using Naro;

class Updater
{
    [STAThread]
    static int Main(string[] args)
    {
        if(args.Length!=2)return 2;
        var stage=new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
        if(!stage.Name.StartsWith(".naro-update-") || stage.Parent==null)return 2;
        var root=stage.Parent.FullName;
        var app=new ProcessStartInfo(Path.Combine(root,"Naro.exe"),"--quiet"){WorkingDirectory=root,UseShellExecute=false};
        try{
            try{using(var old=Process.GetProcessById(int.Parse(args[0])))if(!old.WaitForExit(60000))throw new TimeoutException();}
            catch(ArgumentException){}
            Portable.Replace(root,stage.FullName,()=>{
                using(var next=Process.Start(app)){
                    if(next.WaitForExit(4000))throw new IOException("Naro.exe");
                }
            });
            return 0;
        }catch(Exception e){
            MessageBox.Show((args[1]=="ru"?"Обновление не удалось. Папка резервной копии":"Update failed. Backup location")+
                "\n"+Path.Combine(stage.FullName,"previous")+"\n"+e.Message,"Naro");
            return 1;
        }
    }
}
