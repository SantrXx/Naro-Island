# Requires the installed TinyASR pack and a PCM 16 kHz mono WAV containing speech.
param([Parameter(Mandatory=$true)][string]$Directory,[Parameter(Mandatory=$true)][string]$Wave,
      [string]$Language='ru',[string]$Expected='.')
$ErrorActionPreference='Stop'
$root=(Resolve-Path $Directory).Path
$a=[Reflection.Assembly]::LoadFrom("$root\Naro.exe")
$inst=[Reflection.BindingFlags]'Instance,NonPublic'
$static=[Reflection.BindingFlags]'Static,NonPublic'
$type=$a.GetType('Naro.EnginePackage')
$e=[Activator]::CreateInstance($type,$inst,$null,@('TinyASR',[string]$root),$null)
if(!$type.GetProperty("Ready",$inst).GetValue($e)){throw 'Place installed tinyasr-0b8ad96c next to Naro.exe'}
$path=(Resolve-Path $Wave).Path
$t=$a.GetType('Naro.TinySpeech')
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Threading;
public class SpeechProbe : IDisposable {
    public readonly ManualResetEvent Interim=new ManualResetEvent(false);
    public string Path;
    public Action<string> Preview {get{return s=>{if(!String.IsNullOrWhiteSpace(s))Interim.Set();};}}
    public Action<Stream> Feed {get{return sink=>{
        using(var reader=new BinaryReader(File.OpenRead(Path))){
            reader.BaseStream.Position=12;
            while(true){
                int id=reader.ReadInt32(), len=reader.ReadInt32();
                if(id==0x61746164){
                    while(len>0){
                        var buffer=reader.ReadBytes(Math.Min(3200,len));
                        if(buffer.Length==0)throw new EndOfStreamException();
                        sink.Write(buffer,0,buffer.Length);len-=buffer.Length;
                    }
                    break;
                }
                reader.BaseStream.Seek(len+(len&1),SeekOrigin.Current);
            }
            if(!Interim.WaitOne(12000))throw new Exception("No live text before EOF");
        }
    };}}
    public void Dispose(){Interim.Dispose();}
}
'@
$probe=New-Object SpeechProbe
$probe.Path=$path
try{
    $live=$t.GetMethod('Run',$static).Invoke($null,@($e,$Language,'txt',$probe.Feed,[Threading.CancellationToken]::None,$probe.Preview))
    if(!$probe.Interim.WaitOne(0) -or $live -notmatch $Expected){throw 'No live speech'}
    "PASS nonempty preview before EOF, final text $live"
}finally{$probe.Dispose()}
foreach($format in 'txt','srt','vtt'){
    $result=$t.GetMethod('FileText',$static).Invoke($null,@($e,[string]$path,$Language,$format,[Threading.CancellationToken]::None))
    if($result -notmatch $Expected -or ($format -eq 'txt' -and $result -ne $live) -or
       ($format -eq 'srt' -and $result -notmatch '^1\n\d\d:\d\d:\d\d,\d{3} --> ') -or
       ($format -eq 'vtt' -and $result -notmatch '^WEBVTT\n\n\d\d:\d\d:\d\d\.\d{3} --> ')){throw "Invalid $format"}
    "PASS $format"
}
