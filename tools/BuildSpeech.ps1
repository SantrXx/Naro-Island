# Run in a Rust x86_64-pc-windows-gnu shell with cargo on PATH.
# Produces a separate candidate for review. Does not overwrite the pinned worker.
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$work=Join-Path $root ('build/speech-'+[guid]::NewGuid().ToString('N'))
Expand-Archive -LiteralPath "$root/vendor/tinyasr-src.zip" -DestinationPath $work
Copy-Item -LiteralPath "$root/tools/NaroSpeech.rs" -Destination "$work/src/main.rs"
Push-Location $work
try {
    cargo build --release --offline --bin tinyasr
    if($LASTEXITCODE){throw 'Worker build failed'}
    Copy-Item target/release/tinyasr.exe NaroSpeech.exe
    Get-FileHash NaroSpeech.exe
} finally {Pop-Location}
