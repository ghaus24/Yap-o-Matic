; Installer for Yap-o-Matic. Built by scripts\publish.ps1 from the published folder dist\YapOMatic:
;   iscc /DMyVersion=0.35.3 installer\YapOMatic.iss
; Per-user install (no admin prompt), Start menu shortcut, uninstall entry in Windows' Apps list.
; Installs the .NET 10 Desktop Runtime first if it's missing (Microsoft's installer asks for admin).

#ifndef MyVersion
  #error Pass the version: iscc /DMyVersion=x.y.z
#endif

[Setup]
AppId={{6F2B8C1E-4D7A-4E0B-9C61-3A5E2D9F7B14}
AppName=Yap-o-Matic
AppVersion={#MyVersion}
AppVerName=Yap-o-Matic {#MyVersion}
AppPublisher=Yap-o-Matic
DefaultDirName={autopf}\Yap-o-Matic
DefaultGroupName=Yap-o-Matic
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=Yap-o-Matic-{#MyVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\YapOMatic.exe
UninstallDisplayName=Yap-o-Matic
; The app's single-instance mutex: Setup and the uninstaller ask to close a running copy.
AppMutex=Local\YapOMatic.SingleInstance,Local\WowDictate.SingleInstance
CloseApplications=yes

[Tasks]
Name: desktopicon; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "..\dist\YapOMatic\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[InstallDelete]
; Installed over a copy from when this was WoW Dictate (same AppId; a folder the user picked is reused): its
; program files and shortcuts go. The default "WoW Dictate" folder is replaced altogether, see InitializeWizard.
Type: files; Name: "{app}\WowDictate.*"
Type: filesandordirs; Name: "{app}\addon\WowDictate"
Type: files; Name: "{autoprograms}\WoW Dictate.lnk"
Type: files; Name: "{autodesktop}\WoW Dictate.lnk"

[Icons]
Name: "{autoprograms}\Yap-o-Matic"; Filename: "{app}\YapOMatic.exe"
Name: "{autodesktop}\Yap-o-Matic"; Filename: "{app}\YapOMatic.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\YapOMatic.exe"; Description: "Start Yap-o-Matic now"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Before the files go: the app removes its addon from WoW (found like when installing it; a linked folder is left alone).
Filename: "{app}\YapOMatic.exe"; Parameters: "--remove-addon"; Flags: runhidden waituntilterminated; RunOnceId: "RemoveAddon"

[Code]
const
  // Microsoft's permanent link to the latest .NET 10 Desktop Runtime for 64-bit Windows.
  RuntimeUrl = 'https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe';

var
  DownloadPage: TDownloadWizardPage;
  // The previous install's folder, when it's still named after WoW Dictate and this install moves out of it.
  OldDir: String;

function RuntimeInstalled: Boolean;
var
  F: TFindRec;
begin
  Result := FindFirst(ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\10.*'), F);
  if Result then FindClose(F);
end;

procedure InitializeWizard;
begin
  DownloadPage := CreateDownloadPage('Installing .NET', 'Yap-o-Matic needs the .NET 10 Desktop Runtime from Microsoft.', nil);
  // An update installs into the previous install's folder. One called "WoW Dictate" becomes "Yap-o-Matic"
  // next to it; a folder the user picked themselves is kept.
  if CompareText(ExtractFileName(RemoveBackslashUnlessRoot(WizardDirValue)), 'WoW Dictate') = 0 then
  begin
    OldDir := RemoveBackslashUnlessRoot(WizardDirValue);
    WizardForm.DirEdit.Text := ExtractFilePath(OldDir) + 'Yap-o-Matic';
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  // Once the new copy is in place, the old folder goes (unless the user chose to install into it after all).
  if (CurStep = ssPostInstall) and (OldDir <> '') and
     (CompareText(OldDir, RemoveBackslashUnlessRoot(WizardDirValue)) <> 0) then
    DelTree(OldDir, True, True, True);
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo, MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
begin
  Result := MemoDirInfo;
  if not RuntimeInstalled then
    Result := Result + NewLine + NewLine + 'Also downloads and installs the .NET 10 Desktop Runtime from Microsoft (about 60 MB; Windows asks for permission).';
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Code: Integer;
begin
  Result := True;
  if (CurPageID <> wpReady) or RuntimeInstalled then Exit;
  DownloadPage.Clear;
  DownloadPage.Add(RuntimeUrl, 'windowsdesktop-runtime-win-x64.exe', '');
  DownloadPage.Show;
  try
    try
      DownloadPage.Download;
      Exec(ExpandConstant('{tmp}\windowsdesktop-runtime-win-x64.exe'), '/install /passive /norestart', '', SW_SHOW, ewWaitUntilTerminated, Code);
      // 0 = installed, 3010 = installed, restart later.
      if (Code <> 0) and (Code <> 3010) and not RuntimeInstalled then
        Result := MsgBox('.NET didn''t install (code ' + IntToStr(Code) + '). Yap-o-Matic won''t start without it; ' +
                         'you can install it later from https://dotnet.microsoft.com/download/dotnet/10.0.' + #13#10#13#10 +
                         'Install Yap-o-Matic anyway?', mbConfirmation, MB_YESNO) = IDYES;
    except
      Result := MsgBox('Couldn''t download .NET: ' + GetExceptionMessage + #13#10#13#10 +
                       'You can install it later from https://dotnet.microsoft.com/download/dotnet/10.0. Install Yap-o-Matic anyway?',
                       mbConfirmation, MB_YESNO) = IDYES;
    end;
  finally
    DownloadPage.Hide;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep <> usPostUninstall then Exit;
  // The app's Start with Windows entry.
  RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'YapOMatic');
  RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'WowDictate');
  if UninstallSilent then Exit;
  if MsgBox('Also delete the downloaded speech files (about 2 GB) and your Yap-o-Matic settings?' + #13#10#13#10 +
            'Choose No to keep them for a later reinstall.', mbConfirmation, MB_YESNO) = IDYES then
  begin
    DelTree(ExpandConstant('{localappdata}\YapOMatic'), True, True, True);
    DelTree(ExpandConstant('{userappdata}\YapOMatic'), True, True, True);
  end;
end;
