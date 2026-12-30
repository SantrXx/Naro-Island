// GPL-3.0-only. Compiled against the optional LibreHardwareMonitor 0.9.6 library.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using LibreHardwareMonitor.Hardware;

internal static class NaroSensors
{
    static void Sample(IHardware device,string[] requested,Dictionary<string,string> result)
    {
        if(requested.Length!=0 && !requested.Any(id=>id.StartsWith(device.Identifier.ToString()+"/",StringComparison.Ordinal)))return;
        device.Update();
        foreach(var sensor in device.Sensors){
            string id=sensor.Identifier.ToString();
            if(sensor.SensorType!=SensorType.Temperature && sensor.SensorType!=SensorType.Fan)continue;
            if(requested.Length!=0 && !requested.Contains(id))continue;
            if(requested.Length==0)result[id]=sensor.Name+" · "+id;
            else if(sensor.Value.HasValue && !float.IsNaN(sensor.Value.Value) && !float.IsInfinity(sensor.Value.Value))
                result[id]=sensor.Value.Value.ToString("0.#")+(sensor.SensorType==SensorType.Fan?" RPM":" °C");
        }
        foreach(var child in device.SubHardware)Sample(child,requested,result);
    }
    public static int Main(string[] requested)
    {
        if(new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))return 3;
        Console.OutputEncoding=new UTF8Encoding(false);
        var pc=new Computer();
        try{
            pc.IsCpuEnabled=requested.Length==0 || requested.Any(id=>id.Contains("cpu/"));
            pc.IsGpuEnabled=requested.Length==0 || requested.Any(id=>id.Contains("gpu"));
            pc.IsMotherboardEnabled=requested.Length==0 || requested.Any(id=>!id.Contains("cpu/") && !id.Contains("gpu"));
            pc.Open();
            var json=new JavaScriptSerializer();
            do{
                var result=new Dictionary<string,string>();
                foreach(var device in pc.Hardware)Sample(device,requested,result);
                Console.WriteLine(json.Serialize(result));
                if(requested.Length==0)break;
                var read=Task.Run(()=>Console.ReadLine());
                if(!read.Wait(10000) || read.Result!="next")break;
            }while(true);
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e.Message);return 1;}
        finally{pc.Close();}
    }
}
