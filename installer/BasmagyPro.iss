; Inno Setup Script for Basmagy Pro
[Setup]
AppName=Basmagy Pro
AppVersion=1.0.41
DefaultDirName={autopf}\BasmagyPro
DefaultGroupName=Basmagy Pro
OutputDir=..\Release
OutputBaseFilename=BasmagyPro_Setup
SetupIconFile=..\src\BasmagyPro.Desktop\Resources\Icons\app_icon.ico
UninstallDisplayIcon={app}\BasmagyPro.Desktop.exe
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
