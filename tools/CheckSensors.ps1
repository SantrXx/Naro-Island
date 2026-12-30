param([string]$Directory='build')
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $Directory).Path
$work=New-Item -ItemType Directory -Path (Join-Path $root ('sensors '+[guid]::NewGuid().ToString('N')))
$asm=[Reflection.Assembly]::LoadFrom("$root\Naro.exe")
$instance=[Reflection.BindingFlags]'Instance,NonPublic'
$static=[Reflection.BindingFlags]'Static,NonPublic'
$type=$asm.GetType('Naro.EnginePackage')
$pkg=[Activator]::CreateInstance($type,$instance,$null,@('sensors',[string]$work.FullName),$null)
$dir=$type.GetField('Root',$instance).GetValue($pkg)
$exe=Join-Path $dir NaroSensors.exe
$type.GetMethod('Install',$instance).Invoke($pkg,@([Threading.CancellationToken]::None,[Action[int]]{}))
"PASS sensors installed $((Get-ChildItem $dir -File|Measure-Object -Property Length -Sum).Sum)"
$reader=$asm.GetType('Naro.SensorPackage').GetMethod('Read',$static)
try {
    $sensors=$reader.Invoke($null,@([string]$exe,$null))
    "Discovered $($sensors.Count)"
    $keys=[string[]]@($sensors.Keys|Where-Object {$_ -match '/fan/|/temperature/0$' -or $sensors[$_] -like 'CPU Package*'})
    if($keys.Count){
        foreach($n in 1..2){
            $values=$reader.Invoke($null,@([string]$exe,$keys))
            if($values.Keys | Where-Object {$_ -notin $keys}){throw 'Unexpected sensor'}
            $keys|ForEach-Object {"$_ $($values[$_])"}
        }
    }
} finally {
    $type.GetMethod('Remove',$instance).Invoke($pkg,@())
}
if(Test-Path $exe){throw 'Remove failed'}
"PASS sensor worker shutdown and removal"
