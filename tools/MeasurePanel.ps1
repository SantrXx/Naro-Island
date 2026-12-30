param([Parameter(Mandatory=$true)][string]$Directory,[switch]$Software)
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
$cfg.Animate=$true
if($Software){
 $cfg.SoftwarePanel=$true
}
$cfg.MotionMs=300
$times=@()
$script:frames=0
$intervals=[Collections.Generic.List[double]]::new()
$frameHook=[EventHandler]{
 param($sender,$eventArgs)
 $now=$eventArgs.RenderingTime.TotalMilliseconds
 if($now -gt $script:time){
  if($script:time -gt 0 -and $i -gt 0){$intervals.Add(($now-$script:time))}
  $script:time=$now
  $script:frames++
 }
}
try{
 $w.Show()
 Invoke-ControlAction Navigate @('home',$null,$false)
 Wait-Control 450
 Write-Host "Tier $([Windows.Media.RenderCapability]::Tier -shr 16) RenderMode $(($w | ForEach-Object {[Windows.PresentationSource]::FromVisual($_)}).CompositionTarget.RenderMode)"
 for($i=0;$i -lt 7;$i++){
  $type.GetMethod("Collapse",$inst,$null,[type[]]@([bool]),$null).Invoke($w,@($true))
  Wait-Control 340
  $script:frames=0;$script:time=0
  [Windows.Media.CompositionTarget]::add_Rendering($frameHook)
  $sw=[Diagnostics.Stopwatch]::StartNew()
  Invoke-ControlAction Expand @($false)
  $w.UpdateLayout()
  $sw.Stop()
  Wait-Control 315
  [Windows.Media.CompositionTarget]::remove_Rendering($frameHook)
  if($i -gt 0){ $times+= [math]::Round($sw.Elapsed.TotalMilliseconds,2) }
 }
 $times=$times|Sort-Object
 Write-Host "Expand+layout ms $times, median $((($times[2]+$times[3])/2))"
 if($intervals.Count -eq 0){throw 'No WPF rendering events'}
 $d=$intervals|Sort-Object
 Write-Host "WPF render clock intervals (ms) P50 $($d[[int]($d.Count*.50)]) P95 $($d[[math]::Floor($d.Count*.95)]) max $($d[-1]) n=$($d.Count)"
}finally{[Windows.Media.CompositionTarget]::remove_Rendering($frameHook);Invoke-ControlAction CloseTestWindow;$app.Shutdown();$signal.Dispose()}
