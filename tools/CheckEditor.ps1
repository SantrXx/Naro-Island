param([string]$Directory='build',[string]$Cache,[switch]$Download)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $Directory).Path
$work=New-Item -ItemType Directory -Path (Join-Path $root ('editor '+[guid]::NewGuid().ToString('N')))
$asm=[Reflection.Assembly]::LoadFrom("$root\Naro.exe")
$ctor=[Reflection.BindingFlags]'Instance,NonPublic'
$type=$asm.GetType('Naro.EnginePackage')
$pkg=[Activator]::CreateInstance($type,$ctor,$null,@('editor',[string]$work.FullName),$null)
$dir=$type.GetField('Root',$ctor).GetValue($pkg)
$none=[Threading.CancellationToken]::None
if($Download){
    $type.GetMethod('Install',$ctor).Invoke($pkg,@($none,[Action[int]]{}))
}else{
    $archives=(Resolve-Path -LiteralPath $Cache).Path
    $assemble=$asm.GetType('Naro.EditorPackage').GetMethod('Build',[Reflection.BindingFlags]'Static,NonPublic')
    $assemble.Invoke($null,@($dir,$none,[Action[long]]{},[string]$archives))
}
function Assert-EditorState([bool]$expected){
    if($type.GetProperty('Ready',$ctor).GetValue($pkg,$null) -ne $expected){throw 'Editor state'}
}
Assert-EditorState $true
if(Test-Path -LiteralPath "$dir\ShareX.exe"){throw 'Full ShareX should not be installed'}
"PASS editor installed $((Get-ChildItem $dir -File -Recurse|Measure-Object -Property Length -Sum).Sum)"
Add-Type -AssemblyName System.Drawing
$path=Join-Path $work.FullName (([char]0x42F).ToString()+' image.png')
$image=New-Object System.Drawing.Bitmap 180,96
$image.SetPixel(88,42,[Drawing.Color]::OrangeRed)
$image.Save($path,[Drawing.Imaging.ImageFormat]::Png)
$image.Dispose()
$hash=(Get-FileHash -LiteralPath $path).Hash
foreach($lang in 'ru','en'){
    $result=Join-Path $work.FullName "$lang.png"
    $p=Start-Process -FilePath "$dir\NaroEditor.exe" -WindowStyle Hidden -WorkingDirectory $dir -PassThru -ArgumentList @(('"'+$path+'"'),$lang,('"'+$result+'"'),'--check') -RedirectStandardError "$work\error-$lang.txt" -RedirectStandardOutput "$work\out-$lang.txt"
    $processHandle=$p.Handle
    if(!$p.WaitForExit(30000)){[void]$p.CloseMainWindow();throw 'Editor timeout'}
    if($p.ExitCode -ne 0){Get-Content "$work\error-$lang.txt";throw "Editor export $($p.ExitCode)"}
    $output=[System.Drawing.Bitmap]::FromFile($result)
    try{
        if($output.Width -ne 180 -or $output.Height -ne 96 -or $output.GetPixel(88,42).ToArgb() -ne [Drawing.Color]::OrangeRed.ToArgb()){throw 'PNG pixel mismatch'}
    }finally{$output.Dispose()}
    "PASS editor $lang flattened PNG"
}
$type.GetMethod('Enable',$ctor).Invoke($pkg,@($false))
Assert-EditorState $false
$type.GetMethod('Enable',$ctor).Invoke($pkg,@($true))
Assert-EditorState $true
$type.GetMethod('Remove',$ctor).Invoke($pkg,@())
Assert-EditorState $false
if((Get-FileHash $path).Hash -ne $hash -or !(Test-Path $result) -or (Test-Path "$dir\NaroEditor.exe")){throw 'Removal'}
"PASS disable, enable, removal, source and results preserved"
