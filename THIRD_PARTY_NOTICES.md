# Naro 1.2 · License and third-party notices

Copyright © 2026 AlexG. Modified 30 December 2026.

Naro is free software. You can redistribute it and/or modify it under the
terms of the [GNU General Public License](LICENSE.txt) as published by the
Free Software Foundation, version 3 only (`GPL-3.0-only`). Naro is distributed
without any warranty, including the implied warranties of merchantability
or fitness for a particular purpose. See LICENSE.txt for the full terms.

This applies to the original Naro code in `src/`, the Naro build and testing
scripts, helpers in `tools/`, the cat artwork and the accompanying Naro
documentation. The 1.2 changes include the NAudio upgrade, the file shelf
and preview, LocalSend support, search, capture, speech, translation,
media processing, overlays, the tour, portable updater and licensing.
Earlier releases retain their original terms.

## Corresponding source

Download [Naro-source.zip for 1.2](https://github.com/SantrXx/Naro-Island/releases/download/1.2/Naro-source.zip)
alongside the [portable ZIP and checksums](https://github.com/SantrXx/Naro-Island/releases/tag/1.2).
The [1.2 source tree](https://github.com/SantrXx/Naro-Island/tree/1.2)
also includes the documentation screenshots. Build instructions appear in
[English](README.en.md) and [Russian](README.md). See the speech worker
section below for its separate Rust build.

## Bundled software

Third-party components retain their own licenses and attributions. The license
files are in `vendor/` in the repository and at the root of the portable ZIP.

| Component | Upstream release | Bundled terms |
| --- | --- | --- |
| NAudio.Core.dll and NAudio.Wasapi.dll 2.2.1 | [NAudio v2.2.1](https://github.com/naudio/NAudio/tree/v2.2.1) | MIT in `NAudio.LICENSE` |
| UnitsNet.dll 5.75.0 | [Andreas Gullberg Larsen, 2013](https://github.com/angularsen/UnitsNet/tree/3851b0738b571ec11812b62fb6681bf25b2bb572) | MIT-0 in UnitsNet.LICENSE, NuGet netstandard2.0 |
| FuzzySharp.dll 2.0.2 | [Jacob Bayer, 2018](https://github.com/JakeBayer/FuzzySharp/tree/53b71acd66e53a4ff9f4229348de48295f99c0a5) | MIT in FuzzySharp.LICENSE, NuGet net461 |
| Intel PresentMon 2.6.1 x64 | [PresentMon v2.6.1](https://github.com/GameTechDev/PresentMon/releases/tag/v2.6.1) | MIT in `PresentMon.LICENSE` and upstream third-party terms in `PresentMon.NOTICES` |
| ZXing.Net 0.16.11 | [ZXing.Net v0.16.11.0](https://github.com/micjahn/ZXing.Net/tree/v0.16.11.0) | Apache License 2.0 in `ZXing.LICENSE` |

All listed third-party binaries are unmodified. NAudio comes from NuGet
NAudio.Core and NAudio.Wasapi 2.2.1 (lib/netstandard2.0). Voice capture
uses the Windows winmm.dll directly. NAudio.WinMM is not bundled.
PresentMon.exe is a separate command-line program © 2017–2024 Intel Corporation.
zxing.dll comes from NuGet ZXing.Net 0.16.11 (lib/net48), by Michael Jahn.
ZXing.Net is based on the [ZXing project](https://github.com/zxing/zxing).
The bundled ZXing.Net assembly carries the notice © 2012.

## Source and optional programs

The source ZIP contains the selected upstream library trees (unmodified files,
not the demos) from the linked tags in vendor/naudio-source.zip (NAudio.Core,
NAudio.Wasapi) and vendor/zxing-source.zip (Source/lib, net4.8 project).
UnitsNet-src.zip and FuzzySharp-src.zip contain the repositories at the NuGet source commits.
Naro builds against the included NuGet DLLs. tools/MakeIcon.cs generates
src/Naro.ico. CatNotch, Surface and Chirp draw the UI and synthesize sounds.
Windows fonts and OS components are referenced on the host, never packaged.

Optional [Gyan FFmpeg 9.0.2 essentials](https://www.gyan.dev/ffmpeg/builds/packages/ffmpeg-9.0.2-essentials_build.zip)
is downloaded directly from the distributor on request. The FFmpeg developers
and contributors retain copyright. Naro extracts unmodified ffmpeg.exe,
ffprobe.exe and the supplied GPLv3 LICENSE. See [build information and source](https://www.gyan.dev/ffmpeg/builds/).
The SHA-256 manifest is in src/MediaExtension.cs. External ShareX (22.5.0
detected during development), Krita and separately installed FFmpeg are
not distributed. ShareX integration uses its [documented command line](https://getsharex.com/docs/command-line-arguments).
Cloud dictation providers and local whisper.cpp servers are independent services.

## Offline speech worker

- `NaroSpeech.exe` includes [TinyASR 0.1.0 by Dmytro Karaush and contributors](https://github.com/dkaraush/tinyasr/tree/c2e03f26442ab2e4b9e14c3919a85eede2f86d84), Apache-2.0 in `TinyASR.LICENSE`. The corresponding source package includes the upstream library sources, manifest, README and license in `vendor/tinyasr-src.zip`. Naro adds its own GPL-3.0-only PCM and UTF-8 streaming adapter in `tools/NaroSpeech.rs` as the executable entry point. Library code is unchanged.
- The worker links the Rust standard library from Rust 1.101.0, x86_64-pc-windows-gnu. See `RustStd.NOTICES` for the upstream library and dependency notices (HTML as text). Run `tools/BuildSpeech.ps1` with that Rust toolchain on PATH to build a standalone candidate offline. No external Cargo dependencies are needed. To use a reviewed rebuild, copy the candidate to `vendor/NaroSpeech.exe`, update the worker SHA-256 in `build.ps1` and run `build.ps1 -Package`. PE metadata can change between builds.
- On request Naro downloads the unmodified [Telegram Messenger TinyASR multilingual model and VAD](https://huggingface.co/TelegramMessenger/TinyASR/tree/0b8ad96c026b90e3d47e20fa2b3d7b0c87a68239/models). `en-ru-uk.tzf.gz` uses Apache-2.0. `silero_vad.onnx.gz` uses [Silero VAD](https://github.com/snakers4/silero-vad), © 2020-present Silero Team, MIT in `Silero.LICENSE`. Naro verifies each compressed file and decompresses it without modifying the weights. Neither model is in the portable archive.
- Ollama and its local models are optional, independently installed software. The translator calls the local HTTP API. Naro distributes no Ollama binaries or weights.

## Optional downloads and interfaces

The following archives are fetched from their distributors only when requested.
Their files are outside both Naro ZIPs. The Naro launchers in tools/ are original
GPL-3.0-only code. Repackaging a downloaded extension requires a separate review
of its upstream license, source and notice requirements.

| Component | Origin and terms | Files and changes |
| --- | --- | --- |
| Magick.NET 15.1.2 by Dirk Lemstra | [Q8-x64](https://www.nuget.org/packages/Magick.NET-Q8-x64/15.1.2) and [Core](https://www.nuget.org/packages/Magick.NET.Core/15.1.2), Apache-2.0, additional ImageMagick and delegate notices in Notice.txt | Three unmodified managed and native DLLs, Notice.txt and Copyright.txt. NaroImage.cs is the separate client. |
| whisper.cpp b5907 | [ggml authors, 2023–2026](https://github.com/ggml-org/whisper.cpp/tree/b5907), [MIT](https://github.com/ggml-org/whisper.cpp/blob/b5907/LICENSE) | Unmodified whisper-cli.exe, whisper.dll and CPU ggml DLLs selected by EnginePackage.cs |
| Whisper Tiny, Base and Small | [OpenAI, 2022](https://github.com/openai/whisper/blob/main/LICENSE), MIT. [GGML conversions by ggerganov](https://huggingface.co/ggerganov/whisper.cpp/tree/5359861c739e955e79d9a303bcbc70fb988958b1) | Multilingual ggml-*.bin renamed model.bin, weights unchanged |
| ShareX.ImageEditor 22.5.0 | [ShareX Team, 2007–2026](https://github.com/ShareX/ShareX/tree/v22.5.0/ShareX.ImageEditor), [release](https://github.com/ShareX/ShareX/releases/tag/v22.5.0), GNU GPL, alongside upstream Licenses files | Selected runtime, Avalonia, SkiaSharp, icons, editor DLLs and translations listed in src/Editor.list, unmodified. Renamed runtimeconfig. Separate NaroEditor.cs host based on the [application API](https://github.com/ShareX/ShareX/tree/v22.5.0/ShareX.ImageEditor.App), with a flattened PNG return action. No ShareX.exe. |
| .NET apphost 11.0.0 x64 | [Microsoft](https://www.nuget.org/packages/Microsoft.NETCore.App.Host.win-x64/11.0.0), MIT, included LICENSE.TXT and THIRD-PARTY-NOTICES.TXT in the module | The apphost template is configured to launch NaroEditor.dll. src/EditorPackage.cs pins both archives. |
| LibreHardwareMonitor 0.9.6 | [Project contributors](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/tree/v0.9.6), [MPL 2.0](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/v0.9.6/LICENSE) and [upstream notices](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/v0.9.6/THIRD-PARTY-NOTICES.txt) | Library and dependency DLLs in src/Sensors.list, unmodified. Separate NaroSensors.cs reader. |

Naro implements the [LocalSend protocol](https://github.com/localsend/protocol)
and uses the [QuickLook 4.6.0 pipe interface](https://github.com/QL-Win/QuickLook/blob/4.6.0/QuickLook/PipeServerManager.cs).
QuickLook © 2017–2026 QL-Win Contributors is optional, separate software under GPL-3.0-or-later with its own plug-in licenses. Naro can download the unmodified [QuickLook-4.6.0.zip](https://github.com/QL-Win/QuickLook/releases/tag/4.6.0) directly from its publisher. See [source at 4.6.0](https://github.com/QL-Win/QuickLook/tree/4.6.0). Naro's ZIP contains only its own integration. No PowerToys or WizTree code, graphics or executable is included.
Translation clients use the [MyMemory API](https://mymemory.translated.net/doc/spec.php)
and [LibreTranslate API](https://docs.libretranslate.com/api/operations/translate/).
Their servers and data are outside this distribution.

## NAudio attributions

Copyright © Mark Heath 2020, 2023. The sections below preserve attributions from
the source of the bundled NAudio version.

### Core Audio API code by Ray Molenkamp

~~~text
/*
  LICENSE
  -------
  Copyright (C) 2007 Ray Molenkamp

  This source code is provided 'as-is', without any express or implied
  warranty.  In no event will the authors be held liable for any damages
  arising from the use of this source code or the software it produces.

  Permission is granted to anyone to use this source code for any purpose,
  including commercial applications, and to alter it and redistribute it
  freely, subject to the following restrictions:

  1. The origin of this source code must not be misrepresented; you must not
     claim that you wrote the original source code.  If you use this source code
     in a product, an acknowledgment in the product documentation would be
     appreciated but is not required.
  2. Altered source versions must be plainly marked as such, and must not be
     misrepresented as being the original source code.
  3. This notice may not be removed or altered from any source distribution.
*/
~~~

### SoundScribe interfaces by Vannatech

~~~text
// -----------------------------------------
// SoundScribe (TM) and related software.
// 
// Copyright (C) 2007-2011 Vannatech
// http://www.vannatech.com
// All rights reserved.
// 
// This source code is subject to the MIT License.
// http://www.opensource.org/licenses/mit-license.php
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
// THE SOFTWARE.
// -----------------------------------------
// milligan22963 - ported to nAudio
// -----------------------------------------
~~~

### Cockos WDL resampler

~~~text
// This class based on the Resampler that is part of Cockos WDL
// originally written in C++ and ported to C# for NAudio by Mark Heath
// Used in NAudio with permission from Justin Frankel
// Original WDL License:
//     Copyright (C) 2005 and later Cockos Incorporated
//     
//     Portions copyright other contributors, see each source file for more information
// 
//     This software is provided 'as-is', without any express or implied
//     warranty.  In no event will the authors be held liable for any damages
//     arising from the use of this software.
// 
//     Permission is granted to anyone to use this software for any purpose,
//     including commercial applications, and to alter it and redistribute it
//     freely, subject to the following restrictions:
// 
//     1. The origin of this software must not be misrepresented; you must not
//        claim that you wrote the original software. If you use this software
//        in a product, an acknowledgment in the product documentation would be
//        appreciated but is not required.
//     2. Altered source versions must be plainly marked as such, and must not be
//        misrepresented as being the original software.
//     3. This notice may not be removed or altered from any source distribution.
~~~

### Pitch shifter by Stephan M. Bernsee

~~~text
* COPYRIGHT 1999-2006 Stephan M. Bernsee <smb [AT] dspdimension [DOT] com>
            *
            * 						The Wide Open License (WOL)
            *
            * Permission to use, copy, modify, distribute and sell this software and its
            * documentation for any purpose is hereby granted without fee, provided that
            * the above copyright notice and this license appear in all source copies. 
            * THIS SOFTWARE IS PROVIDED "AS IS" WITHOUT EXPRESS OR IMPLIED WARRANTY OF
            * ANY KIND. See http://www.dspguru.com/wol.htm for more information.
            *
            *****************************************************************************/

    /****************************************************************************
    *
    * This code was converted to C# by Michael Knight
    * madmik3 at gmail dot com. 
    * http://sites.google.com/site/mikescoderama/
~~~

### SpanDSP G.722

~~~text
/// SpanDSP - a series of DSP components for telephony
    /// 
    /// g722_decode.c - The ITU G.722 codec, decode part.
    /// 
    /// Written by Steve Underwood &lt;steveu@coppice.org&gt;
    /// 
    /// Copyright (C) 2005 Steve Underwood
    /// Ported to C# by Mark Heath 2011
    /// 
    /// Despite my general liking of the GPL, I place my own contributions 
    /// to this code in the public domain for the benefit of all mankind -
    /// even the slimy ones who might try to proprietize my work and use it
    /// to my detriment.
    ///  
    /// Based in part on a single channel G.722 codec which is:
    /// Copyright (c) CMU 1993
    /// Computer Science, Speech Group
    /// Chengxiang Lu and Alex Hauptmann
~~~

### ChunkWare SimpleComp

The NAudio compressor credits SimpleComp v1.10, © 2006 ChunkWare Music Software.
