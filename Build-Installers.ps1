$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$project = Join-Path $root 'AudioSeparatorApp\AudioSeparatorApp.csproj'
$outputRoot = Join-Path $root 'instaladores'
$appDirectory = Join-Path $outputRoot 'desktop-app'
$stagingDirectory = Join-Path $outputRoot 'desktop-installer-staging'
$archivePath = Join-Path $stagingDirectory 'AudioSeparatorApp-Desktop.zip'
$setupPath = Join-Path $outputRoot 'AudioSeparatorApp-Desktop-Setup.exe'
$python = (Get-Command python -ErrorAction Stop).Source
$pythonDirectory = Split-Path $python
$modelSource = Join-Path $env:USERPROFILE '.cache\torch\hub\checkpoints\5c90dfd2-34c22ccb.th'
$ytDlpSource = Join-Path $root 'AudioSeparatorApp\YPT\yt-dlp.exe'

if (-not (Test-Path $project)) { throw "Projeto não encontrado: $project" }
if (-not (Test-Path $modelSource)) { throw "Modelo Demucs htdemucs_6s não encontrado: $modelSource" }
if (-not (Test-Path $ytDlpSource)) { throw "yt-dlp não encontrado para incluir no instalador: $ytDlpSource" }

New-Item -ItemType Directory -Path $outputRoot -Force | Out-Null
New-Item -ItemType Directory -Path $appDirectory -Force | Out-Null

dotnet publish $project --configuration Release --runtime win-x64 --self-contained true -p:PublishSingleFile=false --output $appDirectory
if ($LASTEXITCODE -ne 0) { throw 'A publicação do aplicativo Desktop falhou.' }

foreach ($relativePath in @('wwwroot\uploads', 'wwwroot\outputs')) {
    $volatileDirectory = Join-Path $appDirectory $relativePath
    if (Test-Path -LiteralPath $volatileDirectory) { Remove-Item -LiteralPath $volatileDirectory -Recurse -Force }
    New-Item -ItemType Directory -Path $volatileDirectory -Force | Out-Null
}

$separatorSource = Join-Path $root 'AudioSeparatorApp\Python\separate.py'
$separatorDestination = Join-Path $appDirectory 'Python'
if (-not (Test-Path -LiteralPath $separatorSource)) { throw "Script de separação não encontrado: $separatorSource" }
New-Item -ItemType Directory -Path $separatorDestination -Force | Out-Null
Copy-Item -LiteralPath $separatorSource -Destination (Join-Path $separatorDestination 'separate.py') -Force

$ytDlpDestination = Join-Path $appDirectory 'YPT'
New-Item -ItemType Directory -Path $ytDlpDestination -Force | Out-Null
Copy-Item -LiteralPath $ytDlpSource -Destination (Join-Path $ytDlpDestination 'yt-dlp.exe') -Force

$pythonDestination = Join-Path $appDirectory 'python'
New-Item -ItemType Directory -Path $pythonDestination -Force | Out-Null
foreach ($file in @('python.exe', 'pythonw.exe', 'python313.dll', 'python3.dll', 'vcruntime140.dll', 'vcruntime140_1.dll', 'LICENSE.txt')) {
	$source = Join-Path $pythonDirectory $file
	if (Test-Path $source) { Copy-Item -LiteralPath $source -Destination $pythonDestination -Force }
}
foreach ($directory in @('DLLs', 'Lib')) {
	$source = Join-Path $pythonDirectory $directory
	if (-not (Test-Path $source)) { throw "Runtime Python incompleto; diretório ausente: $source" }
	& robocopy $source (Join-Path $pythonDestination $directory) /E /NFL /NDL /NJH /NJS /NC /NS /NP
	if ($LASTEXITCODE -ge 8) { throw "Falha ao empacotar os arquivos Python ($directory)." }
}

$modelDirectory = Join-Path $appDirectory 'models\hub\checkpoints'
New-Item -ItemType Directory -Path $modelDirectory -Force | Out-Null
Copy-Item -LiteralPath $modelSource -Destination (Join-Path $modelDirectory (Split-Path $modelSource -Leaf)) -Force

& (Join-Path $pythonDestination 'python.exe') -c "import torch, demucs; print('Demucs', demucs.__version__, '| Torch', torch.__version__)"
if ($LASTEXITCODE -ne 0) { throw 'O runtime Python empacotado não consegue importar Demucs e PyTorch.' }

$ffmpeg = Join-Path $appDirectory 'ffmpeg\bin\ffmpeg.exe'
$ytDlp = Join-Path $appDirectory 'YPT\yt-dlp.exe'
$separator = Join-Path $appDirectory 'Python\separate.py'
$whisperModel = Join-Path $appDirectory 'models\ggml-tiny.bin'
foreach ($requiredFile in @((Join-Path $appDirectory 'AudioSeparatorApp.exe'), $ffmpeg, $ytDlp, $separator, (Join-Path $modelDirectory '5c90dfd2-34c22ccb.th'), $whisperModel)) {
	if (-not (Test-Path $requiredFile)) { throw "Arquivo necessário não publicado: $requiredFile" }
}

if (Test-Path $stagingDirectory) { Remove-Item -LiteralPath $stagingDirectory -Recurse -Force }
New-Item -ItemType Directory -Path $stagingDirectory -Force | Out-Null
$tar = Get-Command tar.exe -ErrorAction SilentlyContinue
if ($tar) {
	& $tar.Source -a -c -f $archivePath -C $appDirectory .
	if ($LASTEXITCODE -ne 0) { throw 'Falha ao compactar os arquivos publicados do Desktop.' }
}
else {
	Compress-Archive -Path (Join-Path $appDirectory '*') -DestinationPath $archivePath -CompressionLevel Fastest
}

$installerCommand = @'
@echo off
setlocal
set "PACKAGE_DIR=%~dp0"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%PACKAGE_DIR%install.ps1"
exit /b %ERRORLEVEL%
'@
Set-Content -LiteralPath (Join-Path $stagingDirectory 'install.cmd') -Value $installerCommand -Encoding Ascii

$installerScript = @'
$ErrorActionPreference = 'Stop'
$log = Join-Path $env:TEMP 'AudioSeparatorApp-setup.log'
$staging = $null
try {
    $install = Join-Path $env:LOCALAPPDATA 'AudioSeparatorApp'
    $exeName = 'AudioSeparatorApp.exe'
    $running = Get-Process -Name 'AudioSeparatorApp' -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq (Join-Path $install $exeName) }
    if ($running) { throw 'Close AudioSeparatorApp before installing or updating it.' }

    $archive = Join-Path $PSScriptRoot 'AudioSeparatorApp-Desktop.zip'
    if (-not (Test-Path -LiteralPath $archive)) { throw 'The desktop application archive is missing.' }
    $staging = Join-Path $env:LOCALAPPDATA ('AudioSeparatorApp-Setup-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $staging -Force | Out-Null
    Expand-Archive -LiteralPath $archive -DestinationPath $staging -Force -ErrorAction Stop
    $stagedExe = Join-Path $staging $exeName
    if (-not (Test-Path -LiteralPath $stagedExe)) { throw 'The desktop executable was not extracted.' }
    $stagedYtDlp = Join-Path $staging 'YPT\yt-dlp.exe'
    if (-not (Test-Path -LiteralPath $stagedYtDlp)) { throw 'yt-dlp was not extracted. The existing installation was left unchanged.' }

    $audioLibrary = Join-Path $env:LOCALAPPDATA 'AudioSeparatorApp\AudioLibrary'
    New-Item -ItemType Directory -Path $audioLibrary -Force | Out-Null
    $legacyUploads = Join-Path $install 'wwwroot\uploads'
    $audioExtensions = @('.mp3', '.wav', '.flac', '.m4a', '.aac', '.ogg', '.opus', '.wma', '.mp4', '.mkv', '.webm')
    if (Test-Path -LiteralPath $legacyUploads) {
        foreach ($audioFile in Get-ChildItem -LiteralPath $legacyUploads -File) {
            if ($audioExtensions -contains $audioFile.Extension.ToLowerInvariant()) {
                $destination = Join-Path $audioLibrary $audioFile.Name
                if (-not (Test-Path -LiteralPath $destination)) { Copy-Item -LiteralPath $audioFile.FullName -Destination $destination }
            }
        }
    }
    $legacyEdited = Join-Path $install 'wwwroot\outputs\edited'
    if (Test-Path -LiteralPath $legacyEdited) {
        foreach ($directory in Get-ChildItem -LiteralPath $legacyEdited -Directory) {
            $id = $directory.Name
            $legacyMix = Join-Path $directory.FullName 'repertorio.mp3'
            if ($id -match '^[0-9a-fA-F]{32}$' -and (Test-Path -LiteralPath $legacyMix)) {
                $destination = Join-Path $audioLibrary "repertorio-editado-$id.mp3"
                if (-not (Test-Path -LiteralPath $destination)) { Copy-Item -LiteralPath $legacyMix -Destination $destination }
            }
        }
    }

    if (Test-Path -LiteralPath $install) { Remove-Item -LiteralPath $install -Recurse -Force -ErrorAction Stop }
    Move-Item -LiteralPath $staging -Destination $install
    $staging = $null
    $exe = Join-Path $install $exeName

    $shell = New-Object -ComObject WScript.Shell
    $shortcutPaths = @(
        (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Separador de Audio.lnk'),
        (Join-Path ([Environment]::GetFolderPath('Desktop')) 'Separador de Audio.lnk')
    )
    foreach ($shortcutPath in $shortcutPaths) {
        $shortcut = $shell.CreateShortcut($shortcutPath)
        $shortcut.TargetPath = $exe
        $shortcut.WorkingDirectory = $install
        $shortcut.Description = 'Local audio separator'
        $shortcut.Save()
        if (-not (Test-Path -LiteralPath $shortcutPath)) { throw ('Shortcut was not created: ' + $shortcutPath) }
    }

    $uninstaller = Join-Path $env:LOCALAPPDATA 'AudioSeparatorApp-Uninstall.cmd'
    $uninstallerSource = Join-Path $PSScriptRoot 'uninstall.cmd'
    if (-not (Test-Path -LiteralPath $uninstallerSource)) { throw 'The uninstaller script is missing.' }
    Copy-Item -LiteralPath $uninstallerSource -Destination $uninstaller -Force
    $key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\AudioSeparatorApp'
    New-Item -Path $key -Force | Out-Null
    $quote = [char]34
    $uninstallString = 'cmd.exe /c ' + $quote + $quote + $uninstaller + $quote + $quote
    New-ItemProperty -Path $key -Name DisplayName -Value 'Separador de Audio' -PropertyType String -Force | Out-Null
    New-ItemProperty -Path $key -Name DisplayVersion -Value '1.1.2' -PropertyType String -Force | Out-Null
    New-ItemProperty -Path $key -Name Publisher -Value 'AudioSeparatorApp' -PropertyType String -Force | Out-Null
    New-ItemProperty -Path $key -Name InstallLocation -Value $install -PropertyType String -Force | Out-Null
    New-ItemProperty -Path $key -Name DisplayIcon -Value $exe -PropertyType String -Force | Out-Null
    New-ItemProperty -Path $key -Name UninstallString -Value $uninstallString -PropertyType String -Force | Out-Null
    New-ItemProperty -Path $key -Name QuietUninstallString -Value $uninstallString -PropertyType String -Force | Out-Null
    New-ItemProperty -Path $key -Name NoModify -Value 1 -PropertyType DWord -Force | Out-Null
    New-ItemProperty -Path $key -Name NoRepair -Value 1 -PropertyType DWord -Force | Out-Null
    'Installation, shortcuts, and uninstall registration completed.' | Set-Content -LiteralPath $log
    Start-Process -FilePath $exe -WorkingDirectory $install
}
catch {
    $_ | Out-String | Set-Content -LiteralPath $log
    $shell = New-Object -ComObject WScript.Shell
    [void]$shell.Popup("Installation failed. Close the app if it is open. Details: $log", 0, 'Audio Separator Setup', 16)
    exit 1
}
finally {
    if ($staging -and (Test-Path -LiteralPath $staging)) { Remove-Item -LiteralPath $staging -Recurse -Force }
}
'@
Set-Content -LiteralPath (Join-Path $stagingDirectory 'install.ps1') -Value $installerScript -Encoding Ascii

$uninstallerCommand = @'
@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -Command "$ErrorActionPreference='Stop'; $log=Join-Path $env:TEMP 'AudioSeparatorApp-uninstall.log'; try { $install=Join-Path $env:LOCALAPPDATA 'AudioSeparatorApp'; $exe=Join-Path $install 'AudioSeparatorApp.exe'; $running=Get-Process -Name 'AudioSeparatorApp' -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }; if($running){throw 'Close AudioSeparatorApp before uninstalling.'}; $shortcuts=@((Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Separador de Audio.lnk'),(Join-Path ([Environment]::GetFolderPath('Desktop')) 'Separador de Audio.lnk')); foreach($shortcut in $shortcuts){if(Test-Path -LiteralPath $shortcut){Remove-Item -LiteralPath $shortcut -Force}}; if(Test-Path -LiteralPath $install){Remove-Item -LiteralPath $install -Recurse -Force}; $key='HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\AudioSeparatorApp'; if(Test-Path -LiteralPath $key){Remove-Item -LiteralPath $key -Recurse -Force}; 'AudioSeparatorApp was uninstalled.' | Set-Content -LiteralPath $log } catch { $_ | Out-String | Set-Content -LiteralPath $log; exit 1 }"
if errorlevel 1 exit /b 1
del "%~f0"
exit /b 0
'@
Set-Content -LiteralPath (Join-Path $stagingDirectory 'uninstall.cmd') -Value $uninstallerCommand -Encoding Ascii

$iexpress = Join-Path $env:WINDIR 'System32\iexpress.exe'
if (-not (Test-Path $iexpress)) { throw 'O IExpress do Windows não está disponível para gerar o instalador EXE.' }
$sedPath = Join-Path $stagingDirectory 'installer.sed'
$sed = @"
[Version]
Class=IEXPRESS
SEDVersion=3
[Options]
PackagePurpose=InstallApp
ShowInstallProgramWindow=1
HideExtractAnimation=0
UseLongFileName=1
InsideCompressed=0
CAB_FixedSize=0
CAB_ResvCodeSigning=0
RebootMode=N
InstallPrompt=
DisplayLicense=
FinishMessage=Instalacao concluida. O atalho esta no desktop e no menu Iniciar. A extracao inicial pode levar alguns minutos.
TargetName=$setupPath
FriendlyName=Separador de Audio
AppLaunched=cmd.exe /c install.cmd
PostInstallCmd=<None>
AdminQuietInstCmd=
UserQuietInstCmd=
SourceFiles=SourceFiles
[Strings]
FILE0="AudioSeparatorApp-Desktop.zip"
FILE1="install.cmd"
FILE2="uninstall.cmd"
FILE3="install.ps1"
[SourceFiles]
SourceFiles0=$stagingDirectory\
[SourceFiles0]
%FILE0%=
%FILE1%=
%FILE2%=
%FILE3%=
"@
Set-Content -LiteralPath $sedPath -Value $sed -Encoding Ascii
$process = Start-Process -FilePath $iexpress -ArgumentList @('/N', '/Q', $sedPath) -Wait -PassThru
if ($process.ExitCode -ne 0 -or -not (Test-Path $setupPath)) { throw "O IExpress falhou ao criar o instalador EXE (código $($process.ExitCode))." }

Write-Host "Desktop publicado: $appDirectory"
Write-Host "Instalador: $setupPath"
Write-Host "Pacote de recuperação: $archivePath"
