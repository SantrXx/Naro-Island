param([switch]$Package)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'Naro requires 64-bit Windows 10 and .NET Framework 4.8.' }
$out = Join-Path $root 'build'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$references = @(
  'System.dll', 'System.Data.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll',
  'System.Management.dll', 'System.Security.dll', 'System.Web.Extensions.dll',
  'System.Net.Http.dll', 'System.Xaml.dll', 'System.Runtime.WindowsRuntime.dll',
  'WPF\WindowsBase.dll', 'WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll',
  'WPF\UIAutomationProvider.dll'
) | ForEach-Object { "/reference:$(Join-Path $framework $_)" }
$windowsMetadata = Join-Path $env:WINDIR 'System32\WinMetadata'
$runtimeFacade = Join-Path $env:WINDIR 'Microsoft.NET\assembly\GAC_MSIL\System.Runtime\v4.0_4.0.0.0__b03f5f7f11d50a3a\System.Runtime.dll'
$references += "/reference:$runtimeFacade"
$references += Get-ChildItem -LiteralPath $windowsMetadata -Filter '*.winmd' | ForEach-Object { "/reference:$($_.FullName)" }
$references += "/reference:$(Join-Path $root 'vendor/zxing.dll')"
$references += "/reference:$(Join-Path $root 'vendor/NAudio.dll')"
Copy-Item -Path (Join-Path $root 'vendor/NAudio.*') -Destination $out
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$out\NaroMeter.exe" (Join-Path $root "tools\NaroMeter.cs")
if ($LASTEXITCODE -ne 0) { throw 'Meter build failed' }
if ((Get-FileHash "$root/PresentMon.exe").Hash -ne '809C339627136CB618B1C702A330045614D90BED42A9A4C74F0D817D8142845A') { throw 'Expected Intel PresentMon 2.6.1 x64' }
Copy-Item -LiteralPath "$root/PresentMon.exe","$root/vendor/PresentMon.LICENSE","$root/vendor/PresentMon.NOTICES" -Destination $out
$sources = Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' | ForEach-Object FullName
$exe = Join-Path $out 'Naro.exe'
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /utf8output /codepage:65001 "/out:$exe" "/win32manifest:$(Join-Path $root 'src/Naro.manifest')" "/win32icon:$(Join-Path $root 'src/Naro.ico')" "/resource:$(Join-Path $root 'src/Naro.ico'),Naro.Icon" "/resource:$(Join-Path $root 'src/Theme.xaml'),Naro.Theme.xaml" "/resource:$(Join-Path $root 'src/Strings.json'),Naro.Strings.json" @references @sources
if ($LASTEXITCODE -ne 0) { throw 'Naro build failed.' }
Copy-Item -LiteralPath (Join-Path $root 'vendor/zxing.dll') -Destination $out
Copy-Item -LiteralPath (Join-Path $root 'vendor/ZXing.LICENSE') -Destination $out
if ($Package) {
  $release = Join-Path $root 'release'
  New-Item -ItemType Directory -Force -Path $release | Out-Null
  $programFiles = 'Naro.exe','NaroMeter.exe','PresentMon.exe','PresentMon.LICENSE','PresentMon.NOTICES','NAudio.dll','NAudio.LICENSE','zxing.dll','ZXing.LICENSE'
  $projectDocs = 'README.md','README.en.md','LICENSE.txt','THIRD_PARTY_NOTICES.md'
  $packageFiles = @($programFiles | ForEach-Object { Join-Path $out $_ })
  $packageFiles += @($projectDocs | ForEach-Object { Join-Path $root $_ })
  Compress-Archive -LiteralPath $packageFiles -DestinationPath (Join-Path $release 'Naro-win10-x64.zip') -Force
}
Write-Output $exe
