$ErrorActionPreference='Stop'
$root=[IO.Directory]::CreateDirectory((Join-Path (Resolve-Path build) ('проба ql '+[guid]::NewGuid().ToString('N')))).FullName
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path build/Naro.exe))
$inst=[Reflection.BindingFlags]'Instance,NonPublic'
$type=$a.GetType('Naro.EnginePackage')
$e=[Activator]::CreateInstance($type,$inst,$null,@('quicklook',[string]$root),$null)
$type.GetMethod("Install",$inst).Invoke($e,@([Threading.CancellationToken]::None,[Action[int]]{}))
$path=$type.GetField("Root",$inst).GetValue($e)
if(!$type.GetProperty("Ready",$inst).GetValue($e)){throw 'QuickLook missing'}
Write-Host "PASS QuickLook install from GitHub $((Get-Item "$path\QuickLook.exe").VersionInfo.ProductVersion)"
$type.GetMethod("Enable",$inst).Invoke($e,@($false))
if($type.GetProperty("Ready",$inst).GetValue($e)){throw 'QuickLook still enabled'}
[IO.File]::WriteAllText("$path\user.keep",'test')
$type.GetMethod("Remove",$inst).Invoke($e,$null)
if((Test-Path "$path\QuickLook.exe") -or !(Test-Path "$path\user.keep")){throw 'Wrong cleanup'}
Write-Host 'PASS disable, remove, preserve unrelated file'
