# Run each sample in a fresh Windows PowerShell -STA process, next to the unpacked DLLs.
param([Parameter(Mandatory=$true)][string]$Directory)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $Directory).Path
$profile=Join-Path $root ('perf-'+[guid]::NewGuid().ToString('N'))
$signal=[Threading.EventWaitHandle]::new($false,'AutoReset')
$proc=[Diagnostics.Process]::GetCurrentProcess()
$watch=[Diagnostics.Stopwatch]::StartNew()
$asm=[Reflection.Assembly]::LoadFrom((Join-Path $root 'Naro.exe'))
$app=$asm.GetType('Naro.Program').GetMethod('StartApplication',[Reflection.BindingFlags]'Static,NonPublic').Invoke($null,$null)
$type=$asm.GetType('Naro.NaroWindow')
$w=[Activator]::CreateInstance($type,@($signal,$true,[string]$profile))
$timer=New-Object Windows.Threading.DispatcherTimer
$timer.Interval=[TimeSpan]::FromSeconds(5)
$w.add_ContentRendered({
    if ($watch.IsRunning) { $watch.Stop(); $timer.Start() }
})
$timer.Add_Tick({
    $timer.Stop()
    $proc.Refresh()
    [Console]::WriteLine(('{0} ms, WS {1} KiB, private {2} KiB' -f $watch.ElapsedMilliseconds,($proc.WorkingSet64/1024),($proc.PrivateMemorySize64/1024)))
    $app.Shutdown()
})
$w.Show()
[void]$app.Run()
$signal.Dispose()
