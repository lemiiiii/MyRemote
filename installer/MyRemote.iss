[Setup]
AppId={{F174FECC-61BE-4CE0-A899-5A83AD25041F}
AppName=MyRemote
AppVersion={#MyVersion}
AppPublisher=MyRemote
VersionInfoVersion={#MyVersion}.0
VersionInfoDescription=MyRemote Windows 桌面串流客户端
DefaultDirName={code:PreferredPath}
DefaultGroupName=MyRemote
DisableProgramGroupPage=yes
DisableDirPage=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
WizardStyle=modern
OutputDir=..
OutputBaseFilename=MyRemote-{#MyVersion}-Setup-x64
SetupIconFile=MyRemote.ico
UninstallDisplayIcon={app}\MyRemote.exe
Compression=lzma2/normal
SolidCompression=yes
CloseApplications=yes
CloseApplicationsFilter=MyRemote.exe
RestartApplications=no
AllowNoIcons=yes
ShowLanguageDialog=no
InfoBeforeFile=说明.txt

[Languages]
Name: "zhcn"; MessagesFile: "build\ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "快捷方式"

[Files]
Source: "{#Stage}\MyRemote.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Stage}\*.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Stage}\Moonlight\*"; DestDir: "{app}\Moonlight"; Excludes: "portable.dat"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{group}\MyRemote"; Filename: "{app}\MyRemote.exe"; WorkingDir: "{app}"
Name: "{group}\使用指南"; Filename: "{app}\使用指南.txt"
Name: "{userdesktop}\MyRemote"; Filename: "{app}\MyRemote.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\MyRemote.exe"; Description: "启动 MyRemote"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent

[Code]
function GetDriveType(Path: String): Cardinal;
  external 'GetDriveTypeW@kernel32.dll stdcall';

function PreferredPath(Param: String): String;
begin
  if DirExists('E:\') and (GetDriveType('E:\') = 3) then
    Result := 'E:\MyRemote'
  else
    Result := ExpandConstant('{localappdata}\Programs\MyRemote');
end;

