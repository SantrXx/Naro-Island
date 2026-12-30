param([Parameter(Mandatory=$true)][string]$Directory)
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
 $w.Show()
 Wait-Control 200
 $mp4=Join-Path $dir "тест видео.mp4"
 & "$root\ffmpeg.exe" -v error -f lavfi -i testsrc2=size=480x270:rate=25 -t 3 -c:v libx264 -an $mp4
 if($LASTEXITCODE){throw 'Generate MP4'}
 $wav=Join-Path $dir "test.wav"
 & "$root\ffmpeg.exe" -v error -f lavfi -i anullsrc=r=48000:cl=stereo -t 4 $wav
 if($LASTEXITCODE){throw 'Generate WAV'}
 foreach($file in $mp4,$wav){
  Invoke-ControlAction PreviewFile @([string]$file,$null)
  $view=Read-ControlField 'fileViewer'
  if(!$view){throw 'No viewer'}
  $player=$view.Content.Children[1]
  $player.IsMuted=$true
  for($i=0;$i -lt 40 -and !$player.NaturalDuration.HasTimeSpan;$i++){Wait-Control 100}
  if(!$player.NaturalDuration.HasTimeSpan){throw "No duration $file"}
  $view.Content.Children[0].Children[0].Children[0].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
  Wait-Control 1200
  if($player.Position.TotalMilliseconds -le 0){throw 'No progress'}
  Write-Host "PASS Preview $([IO.Path]::GetExtension($file)) $($player.NaturalDuration) $($player.NaturalVideoWidth) $($player.Position)"
  $slider=$view.Content.Children[0].Children[1]
  $slider.Value=2.2
  Wait-Control 200
  if(!$slider.IsEnabled -or $player.Position.TotalSeconds -lt 2){throw 'Seek failed'}
  Write-Host "PASS seek to $($player.Position)"
  $view.Close()
 }
 $png=Join-Path $dir "тест фото.png"
 & "$root\ffmpeg.exe" -v error -f lavfi -i testsrc2=size=1280x720 -frames:v 1 $png
 if($LASTEXITCODE){throw 'Generate PNG'}
 Invoke-ControlAction PreviewFile @([string]$png,$null)
 $view=Read-ControlField 'fileViewer'
 for($i=0;$i -lt 40 -and $view.Content -isnot [Windows.Controls.DockPanel];$i++){Wait-Control 100}
 Wait-Control 100
 $image=$view.Content.Children[1].Content
 $before=$image.Width
 $click=[Windows.Controls.Button]::ClickEvent
 $view.Content.Children[0].Children[2].RaiseEvent([Windows.RoutedEventArgs]::new($click))
 if($image.Width -le $before){throw 'Zoom failed'}
 $view.Content.Children[0].Children[3].RaiseEvent([Windows.RoutedEventArgs]::new($click))
 if($image.Width -ne $before){throw 'Fit failed'}
 $grow=$view.Template.FindName('Grow',$view)
 $old=$view.Width
 $grow.RaiseEvent([Windows.RoutedEventArgs]::new($click))
 if($view.Width -le $old){throw 'Maximize failed'}
 $grow.RaiseEvent([Windows.RoutedEventArgs]::new($click))
 if($view.Width -ne $old){throw 'Restore failed'}
 Write-Host "PASS PNG zoom, fit, maximize and restore"
 $view.Close()
 Invoke-ControlAction Navigate @('work','time',$false)
 $watch=Read-ControlField stopwatch
 $watch.Start()
 Invoke-ControlAction RefreshLabels
 $label=Read-ControlField stopwatchLabel
 $seen=[Collections.Generic.HashSet[string]]::new()
 $sw=[Diagnostics.Stopwatch]::StartNew()
 while($sw.ElapsedMilliseconds -lt 1000){
   [void]$seen.Add($label.Text)
   Wait-Control 5
 }
 Write-Host "CHECK Stopwatch $($seen.Count) different values sampled in one second"
 if($seen.Count -le 10){throw 'Slow clock'}
 $watch.Stop()
}finally{
 Invoke-ControlAction CloseTestWindow
 $app.Shutdown();$signal.Dispose()
 foreach($path in $mp4,$wav,$png){if($path -and (Test-Path -LiteralPath $path)){[IO.File]::Delete($path)}}
}
