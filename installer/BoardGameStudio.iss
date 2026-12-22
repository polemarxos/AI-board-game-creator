; Inno Setup for Board Game Studio.
; At the start it asks: install only for me (no administrator, in %LOCALAPPDATA%\Programs, the default)
; or for all users (administrator, in Program Files). Command line: /CURRENTUSER or /ALLUSERS.
; The app updates itself by replacing its files in this folder (it downloads the portable release file
; by its exact name, never the Setup), so in an all-users install the folder is made writable for users.
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\dist\app"
#endif

[Setup]
AppId={{77A9F627-3A38-55EF-9F78-55B53358EF1E}
AppName=Board Game Studio
AppVersion={#AppVersion}
AppVerName=Board Game Studio {#AppVersion}
AppPublisher=polemarxos
AppPublisherURL=https://polemarxos.github.io/app/board-game-studio/
AppSupportURL=https://github.com/polemarxos/AI-board-game-creator/issues
DefaultDirName={autopf}\BoardGameStudio
DefaultGroupName=Board Game Studio
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
UsePreviousPrivileges=yes
OutputDir=..\dist
OutputBaseFilename=BoardGameStudio-Setup-{#AppVersion}
SetupIconFile=..\assets\icon.ico
UninstallDisplayIcon={app}\BoardGameStudio.exe
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
RestartApplications=no

[Languages]
#if FileExists(CompilerPath + "Languages\Unofficial\Greek.isl")
Name: "greek"; MessagesFile: "compiler:Languages\Unofficial\Greek.isl"
#elif FileExists(CompilerPath + "Languages\Greek.isl")
Name: "greek"; MessagesFile: "compiler:Languages\Greek.isl"
#endif
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Dirs]
; Self-update writes here, also in an all-users install.
Name: "{app}"; Permissions: users-modify

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[UninstallDelete]
; Files the app made itself (update leftovers, downloaded tools, settings, logs)
Type: files; Name: "{app}\BoardGameStudio*.old*"
Type: files; Name: "{app}\*.old.exe"
Type: filesandordirs; Name: "{app}\tools"
Type: filesandordirs; Name: "{app}\build"
Type: filesandordirs; Name: "{app}\data\logs"
Type: filesandordirs; Name: "{app}\data\update"
Type: filesandordirs; Name: "{app}\data\ai-gpu"

[Icons]
Name: "{group}\Board Game Studio"; Filename: "{app}\BoardGameStudio.exe"
Name: "{group}\{cm:UninstallProgram,Board Game Studio}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Board Game Studio"; Filename: "{app}\BoardGameStudio.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\BoardGameStudio.exe"; Description: "{cm:LaunchProgram,Board Game Studio}"; Flags: nowait postinstall skipifsilent shellexec

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if (CurUninstallStep = usUninstall) and not UninstallSilent then
    if MsgBox('Να σβηστούν και τα δεδομένα σου (Games, models, data);' + #13#10 +
              'Delete your data too (Games, models, data)?' + #13#10#13#10 +
              'Όχι / No = μένουν στον φάκελο για επόμενη εγκατάσταση. They stay for a later install.',
              mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
    begin
      DelTree(ExpandConstant('{app}\Games'), True, True, True);
      DelTree(ExpandConstant('{app}\models'), True, True, True);
      DelTree(ExpandConstant('{app}\data'), True, True, True);
    end;
end;
