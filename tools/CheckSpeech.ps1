param([string]$Directory='build',[Parameter(Mandatory=$true)][string]$Wav)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $Directory).Path
$clip=(Resolve-Path -LiteralPath $Wav).Path
$work=New-Item -ItemType Directory -Path (Join-Path $root ('speech '+[guid]::NewGuid().ToString('N')))
$asm=[Reflection.Assembly]::LoadFrom("$root\Naro.exe")
$instance=[Reflection.BindingFlags]'Instance,NonPublic'
$static=[Reflection.BindingFlags]'Static,NonPublic'
$type=$asm.GetType('Naro.EnginePackage')
$read=$asm.GetType('Naro.SpeechEngine').GetMethod('Recognize',$static)
$none=[Threading.CancellationToken]::None
$failures=0
foreach($name in 'tiny','base','small'){
    $pkg=[Activator]::CreateInstance($type,$instance,$null,@($name,[string]$work.FullName),$null)
    try{
        $type.GetMethod('Install',$instance).Invoke($pkg,@($none,[Action[int]]{}))
        $dir=$type.GetField('Root',$instance).GetValue($pkg)
        $size=(Get-ChildItem -LiteralPath $dir -File|Measure-Object -Property Length -Sum).Sum
        $clock=[Diagnostics.Stopwatch]::StartNew()
        $text=$read.Invoke($null,@($pkg,[string]$clip,'ru',-1,'txt',$none,$null,$false))
        if([string]::IsNullOrWhiteSpace($text)){throw 'Empty result'}
        "PASS $name, installed $size bytes, $($clock.ElapsedMilliseconds) ms, $($text.Length) characters"
    }catch{
        $failures++
        "FAIL $name $($_.Exception.GetBaseException().Message)"
    }finally{
        $type.GetMethod('Remove',$instance).Invoke($pkg,@())
    }
}
if($failures){throw 'Model test failed'}
