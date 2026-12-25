# AudioSeparator

AudioSeparator contains independent Windows desktop and Android applications for local audio separation and analysis. No application server or shared account is required.

## Projects

- `AudioSeparatorApp/AudioSeparatorApp.csproj` — Windows desktop application (ASP.NET Core local UI).
- `AudioSeparator.Mobile/AudioSeparator.Mobile.csproj` — Android application built with .NET MAUI.
- `AudioSeparatorApp.sln` — solution containing both projects.

## Features

- Separate audio into six stems: drums, bass, other, vocals, guitar and piano.
- Select stems to remove, listen to the custom mobile mix, then export it as one WAV directly to Android Downloads, named `<song>-editado.wav`.
- Analyze local audio in Portuguese with a song-aware Whisper prompt, then edit/export the automatically formatted chord sheet; opening local chord generation from a search result immediately analyzes that saved audio, and the page lets you choose another saved search or upload a file. Automatic recognition of singing still needs review for exact lyrics.
- Choose Cifra Club or Vagalume as the Desktop and Android song-lyrics lookup provider; the selected provider opens its official search results and retains its own download controls. If Cifra Club blocks embedded display, use the official-page link.
- Edit the generated chord sheet on both platforms; Desktop can download it as text or print it, while Android can share/save it. Automatic singing transcription and chord estimation still require review. Desktop includes the Whisper tiny model in build and publish output; generation can use an uploaded file or the original audio downloaded by a Desktop search.
- Desktop editing supports splitting, deleting, silencing, auditioning, setting per-clip volume, and arranging clips on four overlapping audio tracks. Generate and listen to a complete mix preview before downloading it. Searched/imported audio and edited mixes are kept in `%LOCALAPPDATA%\AudioSeparatorApp\AudioLibrary`. Open **Biblioteca de áudios** to list, preview, re-edit, or delete saved files; the **Buscar música** page also lets you select a previous search and separate it again without downloading it again. Android keeps editor inputs and completed mixes in app storage and provides a picker to reuse or delete them. Android editing supports selecting and auditioning ranges, silencing a chosen range, setting per-clip volume, reordering clips, previewing the completed mix, and exporting after review; it accepts MP3/WAV and decodes MP3 locally.
- Separate audio up to two hours. Desktop separation runs in five-minute chunks and loads the Demucs model once per job (rather than once per chunk), can detect and use CUDA when available, and offers a faster preset with no extra shifts. Android offers a faster preset with reduced segment overlap and requires substantial free storage and processing time.

## Requirements

- .NET 10 SDK and the workloads needed by the target project.
- For Android: Android SDK and Java SDK supported by the installed .NET MAUI workload.
- For the desktop installer: Windows, Python with PyTorch and Demucs installed, plus the Demucs `htdemucs_6s` checkpoint in the Torch Hub checkpoint cache used by `Build-Installers.ps1`.

The repository includes the Whisper model, Android ONNX model, and FFmpeg Windows runtime files. Desktop preferences are stored per Windows user under `%LOCALAPPDATA%\\AudioSeparatorApp\\settings.json`. Build outputs, temporary files, and generated installers are ignored by Git; installers are generated locally with `Build-Installers.ps1`.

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
