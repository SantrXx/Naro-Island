# Windows PowerShell -STA. Records a test patch and system loopback, never a microphone.
param([Parameter(Mandatory=$true)][string]$Directory,[ValidateRange(8,3600)][int]$Seconds=600)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
$root=(Resolve-Path -LiteralPath $Directory).Path
$asm=[Reflection.Assembly]::LoadFrom("$root\Naro.exe")
$cfg=[Activator]::CreateInstance($asm.GetType('Naro.Settings'))
$cfg.SoundSource=0
$cfg.RecordAudio=$true
$dir=New-Item -ItemType Directory -Path (Join-Path $root ('av-'+[guid]::NewGuid().ToString('N')))
$out=Join-Path $dir.FullName 'sync.mp4'
$marker=Join-Path $dir.FullName 'marker.wav'
$encoder=Join-Path $root 'ffmpeg.exe'
$probe=Join-Path $root 'ffprobe.exe'
if(!(Test-Path $probe)){throw 'Place ffmpeg and ffprobe beside test Naro.exe'}
& $encoder -v error -f lavfi -i 'sine=frequency=1234:sample_rate=48000:duration=0.55' -af 'volume=0.3' $marker
if($LASTEXITCODE){throw 'Generate marker'}
$player=New-Object Media.SoundPlayer $marker
$player.Load()
$tile=New-Object Windows.Forms.Form
$tile.FormBorderStyle='None'
$tile.StartPosition='Manual'
$tile.ShowInTaskbar=$false
$tile.TopMost=$true
$tile.BackColor=[Drawing.Color]::Black
$area=[Windows.Forms.Screen]::PrimaryScreen.WorkingArea
$tile.Bounds=[Drawing.Rectangle]::new($area.Right-188,$area.Bottom-140,160,108)
$rec=$null
try{
    $tile.Show()
    $tile.Refresh()
    $bounds=$tile.RectangleToScreen($tile.ClientRectangle)
    $bounds.Inflate(-8,-8)
    $rec=[Activator]::CreateInstance($asm.GetType('Naro.ScreenRecorder'),@([Drawing.Rectangle]$bounds,[string]$out,25,640,$false,1,$cfg.psobject.BaseObject))
    $clock=[Diagnostics.Stopwatch]::StartNew()
    $events=@(2.0,2.55,($Seconds-2.0),($Seconds-1.45))
    $index=0
    while($clock.Elapsed.TotalSeconds -lt $Seconds -and !$rec.Completion.IsCompleted){
        [Windows.Forms.Application]::DoEvents()
        if($index -lt 4 -and $clock.Elapsed.TotalSeconds -ge $events[$index]){
            $white=($index%2 -eq 0)
            $tile.BackColor=if($white){[Drawing.Color]::White}else{[Drawing.Color]::Black}
            $tile.Refresh()
            if($white){$player.Play()}
            $index++
        }
        Start-Sleep -Milliseconds 10
    }
    $rec.Stop()
    $rec.Completion.GetAwaiter().GetResult() | Out-Null
    $tile.Hide()
    $streams=(& $probe -v error -show_entries stream=codec_type,duration -of json -i $out | Out-String|ConvertFrom-Json).streams
    $streams|Format-Table codec_type,duration
    if($streams.Count -ne 2){throw 'Expected audio and video'}
    foreach($start in @(0,($Seconds-4))){
        $log=Join-Path $dir.FullName "video$start.txt"
        $audio=Join-Path $dir.FullName "audio$start.txt"
        $p=Start-Process -FilePath $encoder -ArgumentList "-hide_banner -ss $start -t 4 -i sync.mp4 -an -vf blackdetect=d=0.2:pix_th=0.1 -f null NUL" -WorkingDirectory $dir.FullName -WindowStyle Hidden -RedirectStandardError $log -Wait -PassThru
        $p=Start-Process -FilePath $encoder -ArgumentList "-hide_banner -ss $start -t 4 -i sync.mp4 -vn -af bandpass=f=1234:width_type=h:w=20,silencedetect=n=-56dB:d=0.18 -f null NUL" -WorkingDirectory $dir.FullName -WindowStyle Hidden -RedirectStandardError $audio -Wait -PassThru
        $v=[regex]::Match((Get-Content $log -Raw),'black_end:\s*([\d.]+)')
        $a=[regex]::Match((Get-Content $audio -Raw),'silence_end:\s*([\d.]+)')
        if(!$v.Success -or !$a.Success){throw "Missing marker at $start s"}
        $video=[double]$v.Groups[1].Value
        $sound=[double]$a.Groups[1].Value
        if($video -lt 1 -or $video -gt 3 -or $sound -lt 1 -or $sound -gt 3){throw "Ambiguous markers at $start s"}
        "Window $start s, picture $video s, sound $sound s, delta $([math]::Round(($sound-$video)*1000)) ms"
    }
}finally{
    if($rec){$rec.Stop();try{$rec.Completion.GetAwaiter().GetResult()|Out-Null}catch{};$rec.Dispose()}
    $player.Dispose()
    $tile.Dispose()
    $absolute=[IO.Path]::GetFullPath($dir.FullName)
    if([IO.Path]::GetDirectoryName($absolute) -eq $root -and [IO.Path]::GetFileName($absolute) -match '^av-[0-9a-f]{32}$'){
        foreach($file in Get-ChildItem -LiteralPath $absolute -File){
            if($file.Extension -in '.mp4','.wav','.partial','.txt'){Remove-Item -LiteralPath $file.FullName}
        }
        if(!(Get-ChildItem -LiteralPath $absolute -Force)){Remove-Item -LiteralPath $absolute}
    }
}
