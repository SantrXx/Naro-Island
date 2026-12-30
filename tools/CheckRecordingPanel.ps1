# Windows PowerShell -STA. Use a test desktop with no private playback.
# Captures the test patch and system output only, never the microphone.
param([Parameter(Mandatory=$true)][string]$Directory)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,PresentationCore,System.Drawing,System.Windows.Forms
$root=(Resolve-Path -LiteralPath $Directory).Path
if(!(Test-Path -LiteralPath "$root\ffprobe.exe")){throw 'Put FFmpeg and FFprobe next to test Naro.exe'}
$asm=[Reflection.Assembly]::LoadFrom("$root\Naro.exe")
$inst=[Reflection.BindingFlags]'Instance,NonPublic'
$app=$asm.GetType('Naro.Program').GetMethod('StartApplication',[Reflection.BindingFlags]'Static,NonPublic').Invoke($null,$null)
$type=$asm.GetType('Naro.NaroWindow')
$signal=[Threading.EventWaitHandle]::new($false,'AutoReset')
$dir=[IO.Directory]::CreateDirectory((Join-Path $root ('panel-'+[guid]::NewGuid().ToString('N')))).FullName
$w=[Activator]::CreateInstance($type,@($signal,$true,[string]$dir))
function Wait-RecordingFrame([int]$ms){
    $frame=[Windows.Threading.DispatcherFrame]::new()
    $timer=[Windows.Threading.DispatcherTimer]::new()
    $timer.Interval=[TimeSpan]::FromMilliseconds($ms)
    $timer.add_Tick({$timer.Stop();$frame.Continue=$false})
    $timer.Start()
    [Windows.Threading.Dispatcher]::PushFrame($frame)
}
$cfg=$type.GetField('settings',$inst).GetValue($w)
$cfg.Animate=$false
$cfg.SoundSource=0
$cfg.Output=$dir
$cfg.RecordAudio=$true
$cfg.Format='MP4'
$cfg.RecordCursor=$false
$tile=[Windows.Forms.Form]::new()
$tile.FormBorderStyle='None'
$tile.StartPosition='Manual'
$tile.ShowInTaskbar=$false
$tile.TopMost=$true
$tile.BackColor=[Drawing.Color]::FromArgb(89,46,147)
$work=[Windows.Forms.Screen]::PrimaryScreen.WorkingArea
$tile.Bounds=[Drawing.Rectangle]::new(($work.Right-430),($work.Top+20),410,220)
$video=$null
try{
    if($cfg.ShowRecordingPanel){throw 'Recording panel must default to off'}
    $w.Show()
    $tile.Show()
    $tile.Refresh()
    Wait-RecordingFrame 250
    $point=$tile.PointToScreen([Drawing.Point]::new(92,57))
    $bounds=[Drawing.Rectangle]::new($point.X,$point.Y,160,90)
    foreach($panel in $false,$true){
        $cfg.ShowRecordingPanel=$panel
        $type.GetMethod('StartVideo',$inst).Invoke($w,@([Drawing.Rectangle]$bounds))
        $video=$type.GetField('video',$inst).GetValue($w)
        if(!$video){throw 'Recording not started'}
        Wait-RecordingFrame 1700
        $popup=$app.Windows | Where-Object {$_.GetType().Name -eq 'ToolDialog'} | Select-Object -First 1
        if($panel -ne [bool]$popup){throw 'Unexpected recording indicator'}
        if($popup){
            $popup.Close()
            Wait-RecordingFrame 700
            if($video.Completion.IsCompleted){throw 'Recording stopped on closing the panel'}
        }
        $type.GetMethod('SetOverlayHidden',$inst).Invoke($w,@($true,$false))
        $tray=$type.GetField('tray',$inst).GetValue($w)
        $stop=$tray.ContextMenuStrip.Items | Where-Object {$_.Tag -eq 'video'}
        $stop.PerformClick()
        for($j=0;!$video.Completion.IsCompleted -and $j -lt 100;$j++){Wait-RecordingFrame 100}
        if(!$video.Completion.IsCompleted){throw 'Recording timeout'}
        $type.GetMethod('SetOverlayHidden',$inst).Invoke($w,@($false,$true))
        foreach($sample in 1..12){
            Wait-RecordingFrame 60
            $type.GetMethod('AdvanceNotices',$inst).Invoke($w,@([DateTime]::Now))
            if($type.GetField('expanded',$inst).GetValue($w) -or $type.GetField('body',$inst).GetValue($w).IsVisible){throw 'Panel flashed on tray stop'}
        }
        "PASS tray stop with collapsed panel"
        $file=$video.Completion.GetAwaiter().GetResult()
        $streams=& "$root\ffprobe.exe" -v error -show_entries stream=codec_type -of csv=p=0 -i $file
        if($streams -notcontains 'audio' -or $streams -notcontains 'video'){throw 'Missing tracks'}
        $shot=Join-Path $dir "sample$panel.png"
        & "$root\ffmpeg.exe" -v error -ss 0.9 -i $file -frames:v 1 $shot
        if($LASTEXITCODE){throw 'No frame'}
        $bmp=[Drawing.Bitmap]::new($shot)
        try{$color=$bmp.GetPixel(80,45)}finally{$bmp.Dispose()}
        if($panel -and [Environment]::OSVersion.Version.Build -lt 19041){
            "LIMIT  Window exclusion unavailable before Windows 10 2004"
        }elseif([Math]::Abs($color.R-89)+[Math]::Abs($color.G-46)+[Math]::Abs($color.B-147) -gt 15){
            throw "Test patch obscured, panel=$panel, pixel=$color"
        }else{"PASS  Panel=$panel, both tracks, test patch $color"}
        Wait-RecordingFrame 200
    }
}finally{
    if($video -and !$video.Completion.IsCompleted){$video.Stop();try{[void]$video.Completion.Wait(10000)}catch{}}
    $tile.Dispose()
    $type.GetMethod('CloseTestWindow',$inst).Invoke($w,$null)
    $app.Shutdown()
    $signal.Dispose()
    if([IO.Path]::GetDirectoryName($dir) -eq $root -and [IO.Path]::GetFileName($dir) -match '^panel-[a-f0-9]{32}$'){
        foreach($item in Get-ChildItem -LiteralPath $dir -File){
            if($item.Extension -in '.wav','.mp4','.png','.partial'){Remove-Item -LiteralPath $item.FullName}
        }
    }
}
