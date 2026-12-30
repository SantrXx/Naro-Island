param([string]$Archive)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (!$Archive) { $Archive = Join-Path $root 'release/Naro-win10-x64.zip' }
$work = Join-Path $root ("build/verify-" + [guid]::NewGuid().ToString('N'))
Expand-Archive -LiteralPath $Archive -DestinationPath $work
$projectDocs = 'README.md','README.en.md','LICENSE.txt','THIRD_PARTY_NOTICES.md'
$files = @('NaroSpeech.exe','TinyASR.LICENSE','Silero.LICENSE','RustStd.NOTICES','NaroImage.exe','UnitsNet.dll','UnitsNet.LICENSE','FuzzySharp.dll','FuzzySharp.LICENSE','NaroMeter.exe','PresentMon.exe','PresentMon.LICENSE','PresentMon.NOTICES','Naro.exe','NAudio.Core.dll','NAudio.Wasapi.dll','NAudio.LICENSE','zxing.dll','ZXing.LICENSE') + $projectDocs
if (Compare-Object $files (Get-ChildItem -LiteralPath $work -Name -Force)) { throw 'Unexpected release contents' }
foreach ($file in $files) {
    $src = if ($file -in $projectDocs) { Join-Path $root $file } else { Join-Path $root "build/$file" }
    if ((Get-FileHash -LiteralPath $src).Hash -ne (Get-FileHash -LiteralPath (Join-Path $work $file)).Hash) { throw "File mismatch $file" }
}
$localized = Get-Content -LiteralPath (Join-Path $root 'src/Strings.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$resources = $localized.PSObject.Properties
foreach ($resource in $resources) {
    $entry = $resource.Value
    if (@($entry.PSObject.Properties.Name).Count -ne 2 -or [string]::IsNullOrWhiteSpace($entry.ru) -or [string]::IsNullOrWhiteSpace($entry.en)) {
        throw "Missing translation for $($resource.Name)"
    }
    $ruArgs = @([regex]::Matches($entry.ru,'\{(\d+)(?:[^}]*)\}') | ForEach-Object {$_.Groups[1].Value} | Sort-Object)
    $enArgs = @([regex]::Matches($entry.en,'\{(\d+)(?:[^}]*)\}') | ForEach-Object {$_.Groups[1].Value} | Sort-Object)
    if (($ruArgs -join ',') -ne ($enArgs -join ',')) { throw "Template arguments differ for $($resource.Name)" }
}
foreach ($source in Get-ChildItem (Join-Path $root 'src') -File) {
    if ($source.Extension -notin '.cs','.xaml') { continue }
    $body = Get-Content -LiteralPath $source.FullName -Raw -Encoding UTF8
    foreach ($match in [regex]::Matches($body,'(?:\bL\.T\("|\{naro:LocalText )([a-z0-9.]+)')) {
        if (!$localized.PSObject.Properties[$match.Groups[1].Value]) { throw "Unknown resource $($match.Groups[1].Value) in $($source.Name)" }
    }
}
foreach ($readme in 'README.md','README.en.md') {
    $other = if ($readme -eq 'README.md') { 'README.en.md' } else { 'README.md' }
    $readmeText = Get-Content -LiteralPath (Join-Path $work $readme) -Raw -Encoding UTF8
    if (!$readmeText.Contains("($other)")) { throw "Missing language link in $readme" }
}
Write-Output ("PASS resource keys and placeholders: " + @($resources).Count)
$meter = Start-Process -FilePath (Join-Path $work 'NaroMeter.exe') -ArgumentList '--test' -WindowStyle Hidden -PassThru -Wait
if ($meter.ExitCode -ne 0) { throw 'FPS aggregation test failed' }
$test = Join-Path $work 'checks'
$exe = Join-Path $work 'Naro.exe'
foreach ($name in 'Naro.exe','NaroMeter.exe','NaroImage.exe') {
    $version = [System.Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $work $name))
    if ($version.FileVersion -ne '1.2.0.0' -or $version.ProductVersion -ne '1.2') { throw "Unexpected version in $name" }
}
Write-Output 'PASS Naro, image worker and FPS meter version 1.2'
$app = Start-Process -FilePath $exe -WorkingDirectory $work -ArgumentList @('--self-test', ('"' + $test + '"')) -WindowStyle Hidden -PassThru
if (!$app.WaitForExit(180000)) { throw "Test timed out in $work" }
$log = Join-Path $test 'checks.txt'
$report = Get-Content -LiteralPath $log -Encoding UTF8
Write-Output $test
if ($app.ExitCode -ne 0 -or $report -match '^FAIL ') { $report | Select-Object -Last 12; throw 'Self-test failed' }
foreach ($language in 'ru','en') {
    $profile = Join-Path $work "restart-$language"
    New-Item -ItemType Directory -Path $profile | Out-Null
    Copy-Item -LiteralPath (Join-Path $test "restart-$language.json") -Destination (Join-Path $profile 'settings.json')
    $probe = Start-Process -FilePath $exe -WorkingDirectory $work -ArgumentList @('--check-language', ('"' + $profile + '"'), $language) -WindowStyle Hidden -PassThru
    if (!$probe.WaitForExit(15000) -or $probe.ExitCode -ne 0) { throw "Unpacked app failed to load $language after restart" }
    Write-Output "PASS language after process restart: $language"
}
$lan = Join-Path $work 'lan'
$listener = Start-Process -FilePath $exe -WorkingDirectory $work -ArgumentList @('--test-lan', ('"' + $lan + '"')) -WindowStyle Hidden -PassThru
if (!$listener.WaitForExit(45000) -or $listener.ExitCode -ne 0) { throw "LocalSend loopback test failed in $lan" }
$lines = Get-ChildItem -LiteralPath $lan -Recurse -Filter lan.txt | Get-Content -Encoding UTF8
if (@($lines -match '^PASS ').Count -lt 19) { throw 'Incomplete LAN test' }
Write-Output ("PASS LocalSend loopback and validation " + @($lines -match '^PASS ').Count)
$parseErrors = $null
$tokens = $null
[void][System.Management.Automation.Language.Parser]::ParseFile((Join-Path $test 'pause-check.txt'),[ref]$tokens,[ref]$parseErrors)
if ($parseErrors.Count) { throw 'Failed parsing network pause helper' }
$report | Where-Object { $_ -match '^(SKIP|LIMIT|CHECK) ' }
Write-Output ("PASS " + @($report | Where-Object { $_ -match '^PASS ' }).Count)
Write-Output (Get-FileHash -LiteralPath $Archive).Hash
