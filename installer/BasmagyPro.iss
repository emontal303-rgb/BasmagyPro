; Inno Setup Script for Basmagy Pro (Legacy Fallback Only — Primary Installer is Velopack)
[Setup]
AppId={{8E3C6B42-9F1A-4D87-B5E2-1A9C4F7E2B61}}
AppName=Basmagy Pro
AppVersion=1.0.59
DefaultDirName={autopf}\BasmagyPro
DefaultGroupName=Basmagy Pro
OutputDir=..\Release
OutputBaseFilename=BasmagyPro_Setup
SetupIconFile=..\src\BasmagyPro.Desktop\Resources\Icons\app_icon.ico
UninstallDisplayIcon={app}\BasmagyPro.Desktop.exe
CloseApplications=force
RestartApplications=no
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Files]
Source: "..\Release\BasmagyPro_Portable.exe"; DestDir: "{app}"; DestName: "BasmagyPro.Desktop.exe"; Flags: ignoreversion
Source: "..\src\BasmagyPro.Desktop\Resources\Icons\app_icon.ico"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\Basmagy Pro"; Filename: "{app}\BasmagyPro.Desktop.exe"; IconFilename: "{app}\app_icon.ico"
Name: "{autodesktop}\Basmagy Pro"; Filename: "{app}\BasmagyPro.Desktop.exe"; IconFilename: "{app}\app_icon.ico"

[Run]
Filename: "{app}\BasmagyPro.Desktop.exe"; Description: "تشغيل Basmagy Pro الآن"; Flags: nowait postinstall skipifsilent
