$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem,System.IO.Compression
$project=Split-Path -Parent $PSScriptRoot
$root=[IO.Directory]::CreateDirectory((Join-Path $project ('build/обновление 1.2 '+[guid]::NewGuid()))).FullName
$zip="$project/release/Naro-win10-x64.zip"
$asm=[Reflection.Assembly]::LoadFrom("$project/build/Naro.exe")
$static=[Reflection.BindingFlags]'Static,NonPublic'
$p=$asm.GetType('Naro.Portable')
$extract=$p.GetMethod('Extract',$static)
$replace=$p.GetMethod('Replace',$static)
$release=$asm.GetType('Naro.NaroWindow').GetMethod('ReadRelease',$static)
$sample=@{tag_name='v1.3';assets=@(@{name='Naro-win10-x64.zip';size=1600;digest='sha256:'+('c'*64)})}
function Read-Fixture { $release.Invoke($null,@([string]($sample|ConvertTo-Json -Depth 4))) }
if(!(Read-Fixture)){throw 'Newer release not offered'}
$sample.tag_name='1.2.0'
if(Read-Fixture){throw 'Same release offered'}
$sample.tag_name='1.3'
$sample.prerelease=$true
if(Read-Fixture){throw 'Preview update offered'}
$sample.prerelease=$false
$sample.assets[0].digest=''
$failed=$false
try{Read-Fixture}catch{$failed=$true}
if(!$failed){throw 'Missing SHA-256 accepted'}
"PASS stable, current, prerelease and missing digest"
$bad=[IO.Compression.ZipFile]::Open("$root/bad.zip",'Create')
try{$null=$bad.CreateEntry('../escape')}finally{$bad.Dispose()}
foreach($archive in @("$root/bad.zip",$zip)){
    $dir=[IO.Directory]::CreateDirectory("$root/$([guid]::NewGuid())").FullName
    $failed=$false
    try{$extract.Invoke($null,@($archive,[string]$dir,'999.0',[Threading.CancellationToken]::None))}
    catch{$failed=$true}
    if(!$failed -or (Test-Path "$root/escape")){throw 'Invalid package accepted'}
}
"PASS rejected path traversal and wrong product version"
$stage=[IO.Directory]::CreateDirectory("$root/.naro-update-test").FullName
$extract.Invoke($null,@($zip,[string]$stage,'1.2',[Threading.CancellationToken]::None))
[IO.File]::WriteAllText("$root/Naro.exe",'previous')
[IO.File]::WriteAllText("$root/user.keep",'preserved')
$failed=$false
try{$replace.Invoke($null,@([string]$root,[string]$stage,[Action]{throw 'Launch failed'}))}catch{$failed=$true}
if(!$failed -or [IO.File]::ReadAllText("$root/Naro.exe") -ne 'previous' -or (Test-Path "$root/NaroMeter.exe")){throw 'Rollback failed'}
"PASS rollback after simulated launch error"
$replace.Invoke($null,@([string]$root,[string]$stage,[Action]{}))
if((Get-FileHash "$root/Naro.exe").Hash -ne (Get-FileHash "$project/build/Naro.exe").Hash -or
   [IO.File]::ReadAllText("$root/user.keep") -ne 'preserved' -or
   [IO.File]::ReadAllText("$stage/previous/Naro.exe") -ne 'previous'){throw 'Replacement failed'}
"PASS extraction and replacement of real ZIP with user file and backup preserved"
