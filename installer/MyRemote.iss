[Setup]
AppId={{F174FECC-61BE-4CE0-A899-5A83AD25041F}
AppName=遥映
AppVersion={#MyVersion}
AppPublisher=遥映
VersionInfoVersion={#MyVersion}.0
VersionInfoDescription=遥映 Windows 桌面串流客户端
DefaultDirName={code:PreferredPath}
DefaultGroupName=遥映
UsePreviousGroup=no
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
UninstallDisplayIcon={app}\遥映.exe
Compression=lzma2/normal
SolidCompression=yes
CloseApplications=yes
CloseApplicationsFilter=遥映.exe,MyRemote.exe
RestartApplications=no
AllowNoIcons=yes
ShowLanguageDialog=no
InfoBeforeFile=说明.txt

[Languages]
Name: "zhcn"; MessagesFile: "build\ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "快捷方式"

[Files]
Source: "{#Stage}\遥映.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Stage}\Yaoying-Android.html"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Stage}\*.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Stage}\Moonlight\*"; DestDir: "{app}\Moonlight"; Excludes: "portable.dat"; Flags: ignoreversion recursesubdirs

[InstallDelete]
Type: files; Name: "{app}\MyRemote.exe"; Check: LegacyInstall
Type: files; Name: "{userdesktop}\MyRemote.lnk"; Check: LegacyInstall
Type: files; Name: "{userprograms}\MyRemote\MyRemote.lnk"; Check: LegacyInstall
Type: files; Name: "{userprograms}\MyRemote\使用指南.lnk"; Check: LegacyInstall
Type: dirifempty; Name: "{userprograms}\MyRemote"; Check: LegacyInstall

[Icons]
Name: "{group}\遥映"; Filename: "{app}\遥映.exe"; WorkingDir: "{app}"
Name: "{group}\使用指南"; Filename: "{app}\使用指南.txt"
Name: "{userdesktop}\遥映"; Filename: "{app}\遥映.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\遥映.exe"; Description: "启动遥映"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent

[Code]
function LegacyInstall: Boolean;
var
  OldPath: String;
begin
  Result := RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{F174FECC-61BE-4CE0-A899-5A83AD25041F}_is1', 'InstallLocation', OldPath)
    and (CompareText(RemoveBackslashUnlessRoot(OldPath), ExpandConstant('{app}')) = 0);
end;

function GetDriveType(Path: String): Cardinal;
  external 'GetDriveTypeW@kernel32.dll stdcall';

function PreferredPath(Param: String): String;
begin
  if DirExists('E:\') and (GetDriveType('E:\') = 3) then
    Result := 'E:\遥映'
  else
    Result := ExpandConstant('{localappdata}\Programs\遥映');
end;

