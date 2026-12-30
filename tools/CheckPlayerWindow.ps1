$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Windows.Forms
$a=[Reflection.Assembly]::LoadFrom((Resolve-Path build/Naro.exe))
$p=$a.GetType('Naro.Platform')
$f=[Reflection.BindingFlags]'Static,NonPublic,Public'
$x=[Windows.Forms.Form]::new()
$y=[Windows.Forms.Form]::new()
try{
 foreach($w in $x,$y){$w.Text='Naro verification';$w.Width=220;$w.Height=100;$w.ShowInTaskbar=$false;$w.Show()}
 $y.Activate()
 [Windows.Forms.Application]::DoEvents()
 $focus=$p.GetMethod("ActiveWindow",$f).Invoke($null,$null)
 $prior=$p.GetMethod("RevealMusicWindow",$f).Invoke($null,@($x.Handle))
 if($prior -ne $y.Handle){throw 'Wrong prior window'}
 $c=$y.Handle
 for($i=0;$i -lt 256;$i++){
  $c=$p.GetMethod("GetWindow",$f).Invoke($null,@($c,[int]3))
  if($c -eq $x.Handle -or $c -eq [IntPtr]::Zero){break}
 }
 if($c -ne $x.Handle){throw 'Reveal failed'}
 $p.GetMethod("RestoreMusicWindow",$f).Invoke($null,@($x.Handle,$prior))
 if($p.GetMethod("GetWindow",$f).Invoke($null,@($x.Handle,[int]3)) -ne $y.Handle){throw 'Restore failed'}
 if($focus -ne $p.GetMethod("ActiveWindow",$f).Invoke($null,$null)){throw 'Focus changed'}
 if($x.TopMost){throw 'Changed topmost'}
 "PASS temporary reveal and restore, original focus and z order"
}finally{$x.Dispose();$y.Dispose()}
