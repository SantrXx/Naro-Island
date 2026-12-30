# Windows PowerShell -STA. Opens a temporary shelf file in the actual QuickLook client.
param([string]$Directory='build')
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Diagnostics;
using System.Linq;
public static class QuickLookCheck {
 [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb,IntPtr data);
 delegate bool EnumProc(IntPtr p,IntPtr d);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr w,StringBuilder b,int s);
 [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h,out int pid);
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
 public static bool Visible(string marker) {
    var clients=Process.GetProcessesByName("QuickLook");
    bool found=false;
    try{
       EnumWindows((h,d)=>{
          if(!IsWindowVisible(h))return true;
          int id;GetWindowThreadProcessId(h,out id);
          if(!clients.Any(p=>p.Id==id))return true;
          var title=new StringBuilder(512);GetWindowText(h,title,512);
          found=title.ToString().Contains(marker);
          return !found;
       },IntPtr.Zero);
       return found;
    }finally{foreach(var p in clients)p.Dispose();}
 }
}
"@
if([QuickLookCheck]::Visible("QuickLook - ")){throw 'Close the existing QuickLook preview before testing'}
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,PresentationCore,System.Drawing,System.Windows.Forms
$root=(Resolve-Path -LiteralPath $Directory).Path
$asm=[Reflection.Assembly]::LoadFrom("$root\Naro.exe")
$stat=[Reflection.BindingFlags]'Static,NonPublic'
$inst=[Reflection.BindingFlags]'Instance,NonPublic'
$app=$asm.GetType('Naro.Program').GetMethod('StartApplication',$stat).Invoke($null,$null)
$type=$asm.GetType('Naro.NaroWindow')
$signal=[Threading.EventWaitHandle]::new($false,'AutoReset')
$dir=[IO.Directory]::CreateDirectory((Join-Path $root ('flow-'+[guid]::NewGuid().ToString('N')))).FullName
$w=[Activator]::CreateInstance($type,@($signal,$true,[string]$dir))
function Read-ControlField($name){$type.GetField($name,$inst).GetValue($w)}
function Invoke-ControlAction($name,[object[]]$params){$type.GetMethod($name,$inst).Invoke($w,$params)}
function Wait-Control([int]$ms){
 $frame=[Windows.Threading.DispatcherFrame]::new()
 $timer=[Windows.Threading.DispatcherTimer]::new()
 $timer.Interval=[TimeSpan]::FromMilliseconds($ms)
 $timer.add_Tick({$timer.Stop();$frame.Continue=$false})
 $timer.Start();[Windows.Threading.Dispatcher]::PushFrame($frame)
}
$cfg=Read-ControlField 'settings'
$cfg.Animate=$false;$cfg.ShowRecordingPanel=$false;$cfg.SoundSource=0;$cfg.Output=$dir
try{
 $w.Show();Wait-Control 180
 $file=Join-Path $dir 'тест Naro 42.txt'
 Set-Content -LiteralPath $file -Encoding utf8 -Value 'QuickLook × Naro'
 Invoke-ControlAction Navigate @('work','shelf',$false)
 Invoke-ControlAction AddFilesToShelf @(,([string[]]@($file)))
 for($i=0;$i -lt 50 -and (Read-ControlField 'shelfBusy');$i++){Wait-Control 50}
 $list=Read-ControlField 'shelfList'
 if($list.Items.Count -ne 1){throw "no shelf sample"}
 $list.SelectedIndex=0
 $testMode=$type.GetField('testMode',$inst)
 $source=[Windows.PresentationSource]::FromVisual($w)
 for($i=0;$i -lt 2;$i++){
  $key=[Windows.Input.KeyEventArgs]::new([Windows.Input.Keyboard]::PrimaryDevice,$source,0,[Windows.Input.Key]::Space)
  $key.RoutedEvent=[Windows.Input.Keyboard]::PreviewKeyDownEvent
  $testMode.SetValue($w,$false)
  try{$list.RaiseEvent($key)}finally{$testMode.SetValue($w,$true)}
  if(!$key.Handled){throw 'Space ignored'}
  $clock=[Diagnostics.Stopwatch]::StartNew()
  do{
   Wait-Control 80
   if(Read-ControlField fileViewer){throw 'Naro used the built-in viewer'}
   $visible=[QuickLookCheck]::Visible('Naro 42')
   $pending=Read-ControlField 'previewPending'
  }while(($pending -or ($visible -ne ($i -eq 0))) -and $clock.ElapsedMilliseconds -lt 10000)
  if($visible -ne ($i -eq 0) -or $pending){throw "QuickLook failed at step $i"}
  Write-Host "PASS Space on shelf, QuickLook visible=$visible, $($clock.ElapsedMilliseconds) ms"
 }
}finally{Invoke-ControlAction CloseTestWindow;$app.Shutdown();$signal.Dispose()}
