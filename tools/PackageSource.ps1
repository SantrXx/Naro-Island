$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = Split-Path -Parent $PSScriptRoot
$release = Join-Path $root release
$files = @('build.ps1','README.md','README.en.md','LICENSE.txt','THIRD_PARTY_NOTICES.md','PresentMon.exe',
 'tools/CheckSpeech.ps1','tools/CheckTimeline.ps1','tools/CheckRecordingPanel.ps1','tools/CheckMedia.ps1','tools/CheckQuickLook.ps1','tools/CheckQuickLookInstall.ps1','tools/MeasurePanel.ps1','tools/CheckPlayerWindow.ps1','tools/CheckPreview.ps1','tools/NaroImage.cs','tools/CheckSensors.ps1','tools/CheckEditor.ps1','tools/NaroSensors.cs','src/Sensors.list','tools/NaroEditor.cs','src/Editor.list','tools/MakeIcon.cs','tools/NaroMeter.cs','tools/PackageSource.ps1','tools/CheckRelease.ps1','tools/MeasureStartup.ps1',
 'tools/BuildSpeech.ps1','tools/CheckPortable.ps1','tools/CheckTiny.ps1','vendor/RustStd.NOTICES','tools/NaroUpdate.cs','tools/NaroSpeech.rs','vendor/NaroSpeech.exe','vendor/tinyasr-src.zip','vendor/TinyASR.LICENSE','vendor/Silero.LICENSE','vendor/NAudio.Core.dll','vendor/NAudio.Wasapi.dll','vendor/NAudio.LICENSE',
 'vendor/PresentMon.LICENSE','vendor/PresentMon.NOTICES','vendor/ZXing.LICENSE','vendor/zxing.dll',
 'vendor/UnitsNet.dll','vendor/UnitsNet.LICENSE','vendor/FuzzySharp.dll','vendor/FuzzySharp.LICENSE',
 'vendor/FuzzySharp-src.zip','vendor/UnitsNet-src.zip','vendor/naudio-source.zip','vendor/zxing-source.zip')
$files += Get-ChildItem "$root/src" -File | Where-Object Extension -in '.cs','.xaml','.ico','.manifest','.json' | ForEach-Object { 'src/'+$_.Name }
$target = Join-Path $release 'Naro-source.zip'
$tmp = Join-Path $release ([guid]::NewGuid().ToString('N')+'.zip')
$zip = [IO.Compression.ZipFile]::Open($tmp,'Create')
try {
  foreach ($name in ($files | Sort-Object)) {
    $entry = $zip.CreateEntry($name)
    $entry.LastWriteTime = [DateTimeOffset]::Parse('2000-01-01T00:00:00Z')
    $inputStream = [IO.File]::OpenRead((Join-Path $root $name))
    $outputStream = $entry.Open()
    try { $inputStream.CopyTo($outputStream) } finally { $inputStream.Dispose(); $outputStream.Dispose() }
  }
} finally { $zip.Dispose() }
Move-Item -LiteralPath $tmp -Destination $target -Force
Get-FileHash -LiteralPath $target,"$release/Naro-win10-x64.zip" | ForEach-Object {
  $_.Hash+'  '+[IO.Path]::GetFileName($_.Path)
} | Set-Content -Encoding ASCII -LiteralPath "$release/SHA256.txt"
