# AudioSeparator

AudioSeparator contains independent Windows desktop and Android applications for local audio separation and analysis. No application server or shared account is required.

## Projects

- `AudioSeparatorApp/AudioSeparatorApp.csproj` — Windows desktop application (ASP.NET Core local UI).
- `AudioSeparator.Mobile/AudioSeparator.Mobile.csproj` — Android application built with .NET MAUI.
- `AudioSeparatorApp.sln` — solution containing both projects.

## Features

- Separate audio into six stems: drums, bass, other, vocals, guitar and piano.
- Select stems to remove, listen to the custom mobile mix, then export it as one WAV directly to Android Downloads, named `<song>-editado.wav`.
- Analyze local audio for an estimated lyric transcript and chord sequence.
- Android accepts MP3 and WAV input; MP3 is decoded to WAV on-device.

## Requirements

- .NET 10 SDK and the workloads needed by the target project.
- For Android: Android SDK and Java SDK supported by the installed .NET MAUI workload.
- For the desktop installer: Windows, Python with PyTorch and Demucs installed, plus the Demucs `htdemucs_6s` checkpoint in the Torch Hub checkpoint cache used by `Build-Installers.ps1`.

The repository includes the Whisper model, Android ONNX model, and FFmpeg Windows runtime files. Build outputs, temporary files, and generated installers are ignored by Git; installers are generated locally with `Build-Installers.ps1`.

## Build

Desktop application:

```powershell
dotnet publish .\AudioSeparatorApp\AudioSeparatorApp.csproj --configuration Release --runtime win-x64 --self-contained true
```

Android APK:

```powershell
dotnet publish .\AudioSeparator.Mobile\AudioSeparator.Mobile.csproj --configuration Release --framework net10.0-android -p:AndroidPackageFormat=apk
```

Build the Windows installer after satisfying the desktop model and Python requirements:

```powershell
.\Build-Installers.ps1
```

Generated installers are placed in `instaladores/`.
