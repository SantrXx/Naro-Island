param([Parameter(Mandatory=$true)][string]$Directory)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $Directory).Path
Set-Location $root
$work=New-Item -ItemType Directory -Path ("media "+[guid]::NewGuid().ToString("N"))
$asm=[Reflection.Assembly]::LoadFrom("$root\Naro.exe")
$methods=[Reflection.BindingFlags]'Static,NonPublic'
$ctor=[Reflection.BindingFlags]'Instance,NonPublic'
$type=$asm.GetType('Naro.EnginePackage')
$convert=$asm.GetType('Naro.Conversions').GetMethod('Convert',$methods)
$read=$asm.GetType('Naro.SpeechEngine').GetMethod('Recognize',$methods)
$pkg=[Activator]::CreateInstance($type,$ctor,$null,@('image',[string]$root),$null)
$model=[Activator]::CreateInstance($type,$ctor,$null,@('tiny',[string]$root),$null)
$none=[Threading.CancellationToken]::None
$events=New-Object 'System.Collections.Concurrent.ConcurrentQueue[string]'
$progress=[Delegate]::CreateDelegate([Action[string]],$events,'Enqueue')
$name=([char]0x42F).ToString()+' test'
$sample=Join-Path $work "$name.wav"
& "$root\ffmpeg.exe" -v error -i "$root\voice.wav" -ac 2 -ar 48000 $sample
if($LASTEXITCODE){throw 'Generate 48 kHz recorder fixture'}
$mp3=$asm.GetType('Naro.NaroWindow').GetMethod('EncodeRecording',$methods).Invoke($null,@([string]$sample,'MP3'))
$codec=& "$root\ffprobe.exe" -v error -show_entries stream=codec_name,bit_rate -of csv=p=0 $mp3
if($LASTEXITCODE -or $codec -ne 'mp3,192000'){throw "Expected MP3 192k, got $codec"}
"PASS recorder MP3 192 kbps"
$png=Join-Path $work "$name.png"
$clip=Join-Path $work "$name.mp4"
& "$root\ffmpeg.exe" -v error -f lavfi -i testsrc2=size=480x270:rate=25 -i "$root\voice.wav" -shortest -c:v libx264 -c:a aac $clip
if($LASTEXITCODE){throw 'Generate MP4'}
& "$root\ffmpeg.exe" -v error -i $clip -frames:v 1 $png
if($LASTEXITCODE){throw 'Generate PNG'}
$hash=(Get-FileHash $png).Hash
$run=$asm.GetType('Naro.MediaProcess').GetMethod('Run',$methods)
$token=New-Object Threading.CancellationTokenSource
try{
    $argsLong=[string[]]@('-v','error','-re','-f','lavfi','-i','color=duration=60:size=80x80','-f','null','NUL')
    $token.CancelAfter(400)
    $timer=[Diagnostics.Stopwatch]::StartNew()
    try{$run.Invoke($null,@("$root\ffmpeg.exe",$token.Token,$argsLong)); throw 'Did not cancel'}
    catch{if($_.Exception.GetBaseException() -isnot [OperationCanceledException]){throw}}
    if($timer.Elapsed.TotalSeconds -gt 10){throw 'Slow cancellation'}
    "PASS running FFmpeg cancelled"
}finally{$token.Dispose()}
try{
    $result=$convert.Invoke($null,@([string]$png,[string]$work.FullName,'png',75,[long]10,$true,$false,$none,$progress,$pkg))
    throw 'Accepted an impossible limit'
}catch{if($_.Exception.GetBaseException() -isnot [IO.IOException]){throw}}
if(@(Get-ChildItem -LiteralPath $work.FullName -Filter '*.png').Count -ne 1){throw 'Leaked oversized PNG'}
"PASS impossible limit refused and partial file removed"
$alpha=Join-Path $work 'alpha test.png'
$anim=Join-Path $work 'motion test.png'
& "$root\ffmpeg.exe" -v error -f lavfi -i 'color=red@0.4:size=64x64,format=rgba' -frames:v 1 $alpha
if($LASTEXITCODE){throw 'Generate transparent PNG'}
& "$root\ffmpeg.exe" -v error -f lavfi -i 'testsrc=size=64x64:rate=3' -frames:v 3 -f apng $anim
if($LASTEXITCODE){throw 'Generate APNG'}
foreach($inputPath in $alpha,$anim){
    $prior=(Get-FileHash $inputPath).Hash
    try{
        $convert.Invoke($null,@([string]$inputPath,[string]$work.FullName,'jpeg',75,[long]0,$true,$false,$none,$progress,$pkg))
        throw 'Unexpected frame or transparency loss'
    }catch{if($_.Exception.GetBaseException().Message -notmatch 'APNG|Alpha'){throw}}
    if((Get-FileHash $inputPath).Hash -ne $prior){throw 'Image changed'}
}
"PASS transparent PNG and animated PNG refused for JPEG"
$outAlpha=$convert.Invoke($null,@([string]$alpha,[string]$work.FullName,'webp',80,[long]0,$true,$false,$none,$progress,$pkg))
$pixels=& "$root\ffprobe.exe" -v error -show_entries stream=pix_fmt -of csv=p=0 -i $outAlpha
if($LASTEXITCODE -or $pixels -notmatch 'yuva|rgba|argb|bgra'){throw "Alpha lost $pixels"}
"PASS WebP transparency"
$clipHash=(Get-FileHash $clip).Hash
foreach($format in 'webp','jpeg','png'){
    $result=$convert.Invoke($null,@([string]$png,[string]$work.FullName,$format,80,[long]500000,$true,$false,$none,$progress,$pkg))
    if((Get-Item $result).Length -gt 500000 -or (Get-FileHash $png).Hash -ne $hash){throw 'Image limit or original'}
    "PASS image $format $((Get-Item $result).Length)"
}
foreach($format in 'mp4','mkv','webm'){
    $result=$convert.Invoke($null,@([string]$clip,[string]$work.FullName,$format,80,[long]550000,$false,($format -eq 'mkv'),$none,$progress,$null))
    if((Get-Item $result).Length -gt 550000){throw 'Video limit'}
    "PASS video $format $((Get-Item $result).Length)"
}
if(!($events.ToArray() -match '\d+:\d\d:\d\d')){throw 'Missing FFmpeg progress'}
"PASS FFmpeg progress"
if((Get-FileHash $clip).Hash -ne $clipHash){throw 'Video source changed'}
if(Get-ChildItem -LiteralPath $work.FullName -Filter '*.log*'){throw 'Leftover pass log'}
"PASS video source preserved and logs removed"
foreach($format in 'srt','vtt','txt'){
    $result=$read.Invoke($null,@($model,[string]$clip,'ru',1,$format,$none,$progress,$true))
    $text=Get-Content $result -Encoding UTF8 -Raw
    if(!$text -or ($format -ne 'txt' -and !$text.Contains('-->'))){throw 'Empty subtitles'}
    if($format -ne 'txt'){
        $last=[TimeSpan]::Zero
        $pairs=[regex]::Matches($text,'(?m)^(\d\d:\d\d:\d\d[.,]\d{3}) --> (\d\d:\d\d:\d\d[.,]\d{3})')
        if(!$pairs.Count){throw 'Missing timestamps'}
        foreach($pair in $pairs){
            $start=[TimeSpan]::Parse($pair.Groups[1].Value.Replace(',','.'),[cultureinfo]::InvariantCulture)
            $end=[TimeSpan]::Parse($pair.Groups[2].Value.Replace(',','.'),[cultureinfo]::InvariantCulture)
            if($start -lt $last -or $end -le $start){throw 'Timestamp order'}
            $last=$end
        }
    }
    "PASS $format $text"
}
