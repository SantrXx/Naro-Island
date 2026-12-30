param([switch]$Package)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'Naro requires 64-bit Windows 10 and .NET Framework 4.8.' }
$out = Join-Path $root 'build'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$references = @(
  'System.dll', 'Microsoft.CSharp.dll', 'System.Xml.dll', 'System.IO.Compression.dll', 'System.IO.Compression.FileSystem.dll', 'System.Data.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll',
  'System.Management.dll', 'System.Security.dll', 'System.Web.Extensions.dll', 'System.Web.dll',
  'System.Net.Http.dll', 'System.Xaml.dll', 'System.Runtime.WindowsRuntime.dll', 'Accessibility.dll',
  'WPF\WindowsBase.dll', 'WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll',
  'WPF\UIAutomationProvider.dll', 'WPF\UIAutomationClient.dll', 'WPF\UIAutomationTypes.dll'
) | ForEach-Object { "/reference:$(Join-Path $framework $_)" }
$windowsMetadata = Join-Path $env:WINDIR 'System32\WinMetadata'
$runtimeFacade = Join-Path $env:WINDIR 'Microsoft.NET\assembly\GAC_MSIL\System.Runtime\v4.0_4.0.0.0__b03f5f7f11d50a3a\System.Runtime.dll'
$references += "/reference:$runtimeFacade"
$references += Get-ChildItem -LiteralPath $windowsMetadata -Filter '*.winmd' | ForEach-Object { "/reference:$($_.FullName)" }
$references += "/reference:$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL\netstandard\v4.0_2.0.0.0__cc7b13ffcd2ddd51\netstandard.dll"
$libraries = @{
  'UnitsNet.dll' = 'AD1E3603F091CE319700293BB88D6A94725297DE18949C0D85DDEC2722539F2F'
  'FuzzySharp.dll' = 'D2212DBF28F2553525D8AAC5579914928A62A8896CCF6242182511170A7B6F34'
  'zxing.dll' = '52F00A43F9574A411009899A6236F3EFB5B597FBAE0F3163DFEC9CBB0C1F4D38'
  'NAudio.Core.dll' = 'FCF493FC47A2F478A65303886B975FBDBF714CBB1F2D79F7FCE97E4BB16B01A8'
  'NAudio.Wasapi.dll' = '618EF0E49D64E7A66DFE64BBF6AE81705B9D9683D8A9F321E5C3024D666BDF82'
}
foreach ($name in $libraries.Keys) {
  $path = Join-Path $root "vendor/$name"
  if ((Get-FileHash -LiteralPath $path).Hash -ne $libraries[$name]) { throw "Unexpected dependency hash for $name" }
  $references += "/reference:$path"
  Copy-Item -LiteralPath $path -Destination $out
}
Copy-Item -LiteralPath "$root/vendor/NAudio.LICENSE" -Destination $out
if (Test-Path -LiteralPath "$out/NAudio.dll") {
  if ((Get-FileHash -LiteralPath "$out/NAudio.dll").Hash -ne 'BC4BACC3B8B28D898F1671B79F216CCA439F95EB60CD32D3E3ECAFBECAC42780') { throw 'Unknown build/NAudio.dll. Move it out of build.' }
  Remove-Item -LiteralPath "$out/NAudio.dll"
}
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$out\NaroMeter.exe" (Join-Path $root "tools\NaroMeter.cs")
if ($LASTEXITCODE -ne 0) { throw 'Meter build failed' }
& $compiler /nologo /target:exe /platform:x64 /optimize+ /codepage:65001 "/out:$out\NaroImage.exe" (Join-Path $root "tools\NaroImage.cs")
if ($LASTEXITCODE -ne 0) { throw 'Image worker build failed' }
if ((Get-FileHash "$root/PresentMon.exe").Hash -ne '809C339627136CB618B1C702A330045614D90BED42A9A4C74F0D817D8142845A') { throw 'Expected Intel PresentMon 2.6.1 x64' }
Copy-Item -LiteralPath "$root/PresentMon.exe","$root/vendor/PresentMon.LICENSE","$root/vendor/PresentMon.NOTICES" -Destination $out
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$out\Apply.exe" /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll /reference:System.Windows.Forms.dll "$root\tools\NaroUpdate.cs" "$root\src\Portable.cs"
if ($LASTEXITCODE -ne 0) { throw 'Updater build failed' }
$sources = Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' | ForEach-Object FullName
$exe = Join-Path $out 'Naro.exe'
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /utf8output /codepage:65001 "/out:$exe" "/win32manifest:$(Join-Path $root 'src/Naro.manifest')" "/win32icon:$(Join-Path $root 'src/Naro.ico')" "/resource:$(Join-Path $root 'src/Naro.ico'),Naro.Icon" "/resource:$(Join-Path $root 'src/Theme.xaml'),Naro.Theme.xaml" "/resource:$(Join-Path $root 'src/Strings.json'),Naro.Strings.json" "/resource:$(Join-Path $root 'tools/NaroEditor.cs'),Naro.EditorSource" "/resource:$(Join-Path $root 'src/Editor.list'),Naro.EditorList" "/resource:$(Join-Path $root 'tools/NaroSensors.cs'),Naro.SensorSource" "/resource:$(Join-Path $root 'src/Sensors.list'),Naro.SensorList" "/resource:$out\Apply.exe,Naro.Updater" @references @sources
if ($LASTEXITCODE -ne 0) { throw 'Naro build failed.' }
Copy-Item -LiteralPath "$root/vendor/UnitsNet.LICENSE","$root/vendor/FuzzySharp.LICENSE" -Destination $out
Copy-Item -LiteralPath (Join-Path $root 'vendor/ZXing.LICENSE') -Destination $out
Copy-Item -LiteralPath "$root/LICENSE.txt","$root/THIRD_PARTY_NOTICES.md" -Destination $out
$oldNotice = Join-Path $out 'Naro-MIT.txt'
if ((Test-Path -LiteralPath $oldNotice) -and (Get-FileHash -LiteralPath $oldNotice).Hash -eq 'CE9CED66ABA1AD40ADD49C8742FED580B5F10C5FB5CD286A34F728E010831F19') {
  Remove-Item -LiteralPath $oldNotice
}
if ((Get-FileHash "$root/vendor/NaroSpeech.exe").Hash -ne '2A05D8A3EB7DE585895D9E96BB0C7709776D93F938BB4B8B70F26F6DAAFDDE16') { throw 'Unexpected TinyASR helper' }
Copy-Item "$root/vendor/NaroSpeech.exe","$root/vendor/TinyASR.LICENSE","$root/vendor/Silero.LICENSE","$root/vendor/RustStd.NOTICES" -Destination $out
if ($Package) {
  $release = Join-Path $root 'release'
  New-Item -ItemType Directory -Force -Path $release | Out-Null
  $programFiles = 'Naro.exe','NaroMeter.exe','PresentMon.exe','PresentMon.LICENSE','PresentMon.NOTICES','NAudio.Core.dll','NAudio.Wasapi.dll','NAudio.LICENSE','zxing.dll','ZXing.LICENSE'
  $programFiles += 'NaroSpeech.exe','TinyASR.LICENSE','Silero.LICENSE','RustStd.NOTICES','NaroImage.exe','UnitsNet.dll','UnitsNet.LICENSE','FuzzySharp.dll','FuzzySharp.LICENSE'
  $projectDocs = 'README.md','README.en.md','LICENSE.txt','THIRD_PARTY_NOTICES.md'
  $packageFiles = @($programFiles | ForEach-Object { Join-Path $out $_ })
  $packageFiles += @($projectDocs | ForEach-Object { Join-Path $root $_ })
  Compress-Archive -LiteralPath $packageFiles -DestinationPath (Join-Path $release 'Naro-win10-x64.zip') -Force
  & "$root/tools/PackageSource.ps1"
}
Write-Output $exe
