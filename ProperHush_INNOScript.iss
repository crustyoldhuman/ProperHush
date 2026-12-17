#define MyAppName "ProperHush"
#define MyAppPublisher "crustyoldhuman"
#define MyAppURL "https://github.com/crustyoldhuman/ProperHush"
#define MyAppExeName "ProperHush.exe"
#define PublishDir "obj\publish-inno-win-x64"
#define EapoInstallerName "EqualizerAPO-x64-1.4.2.exe"
#define EapoDepsDir "Installer\Dependencies"
#define MyAppVersion GetStringFileInfo(PublishDir + "\" + MyAppExeName, PRODUCT_VERSION)

#if MyAppVersion == ""
  #define MyAppVersion "1.0.1"
#endif

[Setup]
; Keep AppId fixed across all future releases so upgrades overwrite in place
AppId={{B7D5A3F1-9C4E-4B82-A6D1-3F2E8C7A1940}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
AllowNoIcons=yes
LicenseFile=LICENSE.txt
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
AppMutex=Local\ProperHush_SingleInstance
CloseApplications=yes
CloseApplicationsFilter=*.exe
RestartApplications=no
DisableDirPage=no
DisableWelcomePage=no
UsePreviousAppDir=yes
DirExistsWarning=no
DisableProgramGroupPage=yes
OutputDir=OutputBuilds
OutputBaseFilename={#MyAppName}_{#MyAppVersion}_Setup_x64
SetupIconFile=Assets\ProperHush.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern dark windows11 includetitlebar hidebevels
WizardImageFile=SideImage.png
WizardSmallImageFile=TopImage.png
WizardBackImageFile=SetupBackground.png
WizardBackImageFileDynamicDark=SetupBackground.png
VersionInfoVersion=1.0.0.0
VersionInfoDescription=ProperHush Setup Wizard
WizardBackImageOpacity=75

[LangOptions]
WelcomeFontName=Trebuchet MS
DialogFontSize=10

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Messages]
SetupWindowTitle={#MyAppName} {#MyAppVersion} Setup Guru
WelcomeLabel1={#MyAppName} {#MyAppVersion}%nHush your sound, properly.
WelcomeLabel2=This installer bestows your computer with ProperHush, a program made to easily automate night time sound modes on your PC's audio devices.%n%n**IMPORTANT!** The installer also walks you through the required installation for Equalizer-APO, the free and open-source audio engine that ProperHush depends on to access system level audio options without needing expensive licenses or scary permissions.%nWhen prompted by this installer, complete the launched E-APO installation and set your output devices in E-APO's Device Selector window, before resuming the setup here.%n%nClosing other running programs before using this installer is recommended. 
ClickNext=Click "Next" to continue with the installation process. ↓↓↓

WizardLicense=License Agreement
LicenseLabel=Here's a page of legal jargon regarding usage rights. To defeat the agreement page, you must accept the terms before continuing with the installation.
LicenseLabel3=TL;DR: "ProperHush is free to use, provided you release the source code under the same terms."
LicenseAccepted=Accept license
LicenseNotAccepted=Refuse license

WizardSelectDir=Installation Location
SelectDirDesc=Where would you like to install ProperHush on your system?
SelectDirLabel3=If you'd like to install to a different location click "Browse...". 
SelectDirBrowseLabel=Is the default location below okay? Click "Next" below when you're ready.
BrowseDialogTitle=Where should ProperHush go?
BrowseDialogLabel=Select the installation location from your folders below, then click OK. 
DiskSpaceMBLabel=ProperHush needs at least [mb] MB of disk space to install. 
CannotInstallToNetworkDrive=ProperHush does not like Network drives.
CannotInstallToUNCPath=ProperHush does not like UNC paths. 
DirExists=Looks like that folder %1 already exists! If you're trying to reinstall/update ProperHush, this is probably fine. But if you're not...I'm not responsible for what was in that folder before (like your old settings!)%n%nContinue installing ProperHush to that folder anyway?

WizardSelectTasks=Want a desktop icon?
SelectTasksDesc=The installer can put a shortcut to ProperHush on your desktop.
SelectTasksLabel2=If you want the icon, check the box below.%n%nOtherwise, just click "Next". 

ReadyLabel1=(!) If Equalizer-APO is not installed, an installer will launch before ProperHush setup is finished. Complete the E-APO installation and set your output devices there before returning here.
ReadyLabel2a=Click "Install" when you're ready to get this show on the road.
WizardReady=ProperHush preparations complete. Ready to install!

WizardInstalling=Here we go...installing ProperHush files...ow...OW....
InstallingLabel=Moving data...looking for frequencies...drawing UI...prepping schedule...creating options...

WizardPreparing=Hmmm....what's this now? 
PreparingDesc=It looks like ProperHush is already opened on your system.
ApplicationsFound=In order to continue, it has to be shut down first. Do you want to terminate the process now?
CloseApplications=Yes, please!
DontCloseApplications=No. I want this to fail.

FinishedHeadingLabel=ProperHush, acquired!
FinishedLabel=Congratulations! You did it. The ProperHush installation was successful and is now complete.%n%nIf you skipped the Equalizer-APO installation, you must install it before using ProperHush. If it's already on your machine, open ProperHush and a "Browse" button will be shown to point towards your E-APO folder to complete setup manually.
ClickFinish=Hit the "Finish" button below to start using ProperHush now.%n%nHappy hushing! 

ExitSetupTitle= Installation interrupted! 
ExitSetupMessage=Exiting the installer now will cancel the setup process.%nIs that what you truly desire?

ConfirmUninstall=Uninstalling?%n%nClick "Yes" to uninstall ProperHush%nClick "No" to keep ProperHush
UninstallAppFullTitle=ProperHush Removal
UninstalledAll=ProperHush has been removed.
WizardUninstalling=Removing ProperHush...
UninstallStatusLabel=I'll never forget the fun we had. Hushing your audio device. 
StatusUninstalling=Removing myself...what happens to me after this, I wonder?

SetupAlreadyRunning=The ProperHush Setup Guru is already running.

[CustomMessages]
CreateDesktopIcon= I want the shortcut

[InstallDelete]
Type: filesandordirs; Name: "{app}\cs"
Type: filesandordirs; Name: "{app}\de"
Type: filesandordirs; Name: "{app}\es"
Type: filesandordirs; Name: "{app}\fr"
Type: filesandordirs; Name: "{app}\it"
Type: filesandordirs; Name: "{app}\ja"
Type: filesandordirs; Name: "{app}\ko"
Type: filesandordirs; Name: "{app}\pl"
Type: filesandordirs; Name: "{app}\pt-BR"
Type: filesandordirs; Name: "{app}\ru"
Type: filesandordirs; Name: "{app}\tr"
Type: filesandordirs; Name: "{app}\zh-Hans"
Type: filesandordirs; Name: "{app}\zh-Hant"

[Files]
; ProperHush self-contained build (includes LICENSE.txt and THIRD_PARTY_LICENSES.txt)
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

; Bundled Equalizer APO GPL-2.0 license attribution
Source: "{#EapoDepsDir}\EqualizerAPO_LICENSE.txt"; DestDir: "{app}"; DestName: "EqualizerAPO_LICENSE.txt"; Flags: ignoreversion

; Official Equalizer APO x64 installer (extracted to {tmp} only if EAPO is missing)
Source: "{#EapoDepsDir}\{#EapoInstallerName}"; Flags: dontcopy

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent
Filename: "https://www.twitch.tv/crustyoldhuman"; Description: "Check out Crustyoldhuman's Twitch"; Flags: shellexec runasoriginaluser postinstall unchecked
Filename: "https://www.youtube.com/@crustyoldhuman"; Description: "Check out Crustyoldhuman's YouTube"; Flags: shellexec runasoriginaluser postinstall unchecked

[Code]
const
  ProperHushWmClose = $0010;

var
  EapoPage: TWizardPage;
  EapoDescLabel: TLabel;
  EapoStatusLabel: TLabel;
  InstallEapoButton: TNewButton;
  RecheckEapoButton: TNewButton;
  SkipEapoCheckBox: TNewCheckBox;
  EapoAutoLaunched: Boolean;
  EapoRunning: Boolean;
  ProperHushClosedForUninstall: Boolean;

function HasEapoMarkers(const DirPath: String): Boolean;
begin
  Result :=
    FileExists(AddBackslash(DirPath) + 'EqualizerAPO.dll') or
    FileExists(AddBackslash(DirPath) + 'DeviceSelector.exe') or
    FileExists(AddBackslash(DirPath) + 'Configurator.exe') or
    FileExists(AddBackslash(DirPath) + 'Editor.exe');
end;

function TryResolveEapoConfigDir(const CandidatePath: String; var ConfigDir: String): Boolean;
var
  CleanPath: String;
  ParentDir: String;
  SubConfigDir: String;
begin
  Result := False;
  CleanPath := RemoveBackslashUnlessRoot(Trim(CandidatePath));
  if (CleanPath = '') or (not DirExists(CleanPath)) then
    Exit;

  if CompareText(ExtractFileName(CleanPath), 'config') = 0 then
  begin
    ParentDir := ExtractFileDir(CleanPath);
    if (ParentDir <> '') and (HasEapoMarkers(ParentDir) or FileExists(AddBackslash(CleanPath) + 'config.txt')) then
    begin
      ConfigDir := CleanPath;
      Result := True;
      Exit;
    end;
  end;

  SubConfigDir := AddBackslash(CleanPath) + 'config';
  if DirExists(SubConfigDir) and (HasEapoMarkers(CleanPath) or FileExists(AddBackslash(SubConfigDir) + 'config.txt')) then
  begin
    ConfigDir := SubConfigDir;
    Result := True;
  end;
end;

function TryFindEapoConfigInRegistryRoot(const RootKey: Integer; var ConfigDir: String): Boolean;
var
  RegPath: String;
begin
  Result := False;
  if RegQueryStringValue(RootKey, 'SOFTWARE\EqualizerAPO', 'InstallPath', RegPath) and TryResolveEapoConfigDir(RegPath, ConfigDir) then
  begin
    Result := True;
    Exit;
  end;

  if RegQueryStringValue(RootKey, 'SOFTWARE\EqualizerAPO', 'ConfigPath', RegPath) and TryResolveEapoConfigDir(RegPath, ConfigDir) then
    Result := True;
end;

function TryFindEapoConfigInUninstallRoot(const RootKey: Integer; var ConfigDir: String): Boolean;
var
  SubKeys: TArrayOfString;
  I: Integer;
  SubKeyPath: String;
  DisplayName: String;
  InstallLoc: String;
begin
  Result := False;
  if not RegGetSubkeyNames(RootKey, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall', SubKeys) then
    Exit;

  for I := 0 to GetArrayLength(SubKeys) - 1 do
  begin
    SubKeyPath := 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\' + SubKeys[I];
    if RegQueryStringValue(RootKey, SubKeyPath, 'DisplayName', DisplayName) then
    begin
      DisplayName := Lowercase(DisplayName);
      if (Pos('equalizer apo', DisplayName) > 0) or (Pos('equalizerapo', DisplayName) > 0) then
      begin
        if RegQueryStringValue(RootKey, SubKeyPath, 'InstallLocation', InstallLoc) and TryResolveEapoConfigDir(InstallLoc, ConfigDir) then
        begin
          Result := True;
          Exit;
        end;
      end;
    end;
  end;
end;

function FindEapoConfigDir(var ConfigDir: String): Boolean;
begin
  // 1. Default install locations
  if TryResolveEapoConfigDir('C:\Program Files\EqualizerAPO', ConfigDir) or
     TryResolveEapoConfigDir(ExpandConstant('{autopf64}\EqualizerAPO'), ConfigDir) then
  begin
    Result := True;
    Exit;
  end;

  // 2. Equalizer APO registry keys (64-bit and 32-bit views)
  if TryFindEapoConfigInRegistryRoot(HKLM64, ConfigDir) or
     TryFindEapoConfigInRegistryRoot(HKLM32, ConfigDir) then
  begin
    Result := True;
    Exit;
  end;

  // 3. Windows Uninstall entries for custom install paths
  if TryFindEapoConfigInUninstallRoot(HKLM64, ConfigDir) or
     TryFindEapoConfigInUninstallRoot(HKLM32, ConfigDir) or
     TryFindEapoConfigInUninstallRoot(HKCU, ConfigDir) then
  begin
    Result := True;
    Exit;
  end;

  Result := False;
end;

function IsEapoInstalled(): Boolean;
var
  UnusedConfigDir: String;
begin
  Result := FindEapoConfigDir(UnusedConfigDir);
end;

procedure UpdateEapoPageState();
var
  Installed: Boolean;
begin
  Installed := IsEapoInstalled();

  if Installed then
  begin
    EapoStatusLabel.Caption := 'Status: Equalizer APO is installed. Click Next to finish setup.';
    InstallEapoButton.Enabled := False;
    RecheckEapoButton.Enabled := False;
    SkipEapoCheckBox.Visible := False;
    WizardForm.NextButton.Enabled := True;
  end
  else
  begin
    EapoStatusLabel.Caption :=
      'Status: Equalizer APO was not detected.' + #13#10 +
      'Run the Equalizer APO installer above, or check the option below to finish without it.';
    InstallEapoButton.Enabled := not EapoRunning;
    RecheckEapoButton.Enabled := not EapoRunning;
    SkipEapoCheckBox.Visible := True;
    SkipEapoCheckBox.Enabled := not EapoRunning;
    WizardForm.NextButton.Enabled := (not EapoRunning) and SkipEapoCheckBox.Checked;
  end;
end;

procedure RunEapoInstaller();
var
  EapoTempPath: String;
  ResultCode: Integer;
begin
  if EapoRunning then
    Exit;

  EapoRunning := True;
  try
    EapoStatusLabel.Caption :=
      'Status: Running Equalizer APO installer...' + #13#10 +
      'Complete the wizard and select your audio playback device(s) in Device Selector, which will automatically open during the Equalizer-APO setup.';
    InstallEapoButton.Enabled := False;
    RecheckEapoButton.Enabled := False;
    SkipEapoCheckBox.Enabled := False;
    WizardForm.NextButton.Enabled := False;
    WizardForm.Update;

    EapoTempPath := ExpandConstant('{tmp}\{#EapoInstallerName}');
    if not FileExists(EapoTempPath) then
      ExtractTemporaryFile('{#EapoInstallerName}');

    if not Exec(EapoTempPath, '', '', SW_SHOWNORMAL, ewWaitUntilTerminated, ResultCode) then
    begin
      MsgBox(
        'Failed to launch the Equalizer APO installer: ' + SysErrorMessage(ResultCode),
        mbError,
        MB_OK);
    end;
  finally
    EapoRunning := False;
    UpdateEapoPageState();
  end;
end;

procedure OnInstallEapoButtonClick(Sender: TObject);
begin
  RunEapoInstaller();
end;

procedure OnRecheckEapoButtonClick(Sender: TObject);
begin
  UpdateEapoPageState();
end;

procedure OnSkipEapoCheckBoxClick(Sender: TObject);
begin
  UpdateEapoPageState();
end;

procedure InitializeWizard();
begin
  EapoAutoLaunched := False;
  EapoRunning := False;

  // Custom page placed after file installation (wpInstalling) and before wpFinished
  EapoPage := CreateCustomPage(
    wpInstalling,
    'Required Dependency: Equalizer APO',
    'Equalizer APO is required for ProperHush audio processing.');

  EapoDescLabel := TLabel.Create(EapoPage);
  EapoDescLabel.Parent := EapoPage.Surface;
  EapoDescLabel.Left := 0;
  EapoDescLabel.Top := 0;
  EapoDescLabel.Width := EapoPage.SurfaceWidth;
  EapoDescLabel.Height := ScaleY(62);
  EapoDescLabel.AutoSize := False;
  EapoDescLabel.WordWrap := True;
  EapoDescLabel.Transparent := True;
  EapoDescLabel.Caption :=
    'ProperHush requires Equalizer APO (free / open source) to apply Night Mode and Voice Boost filters. ' +
    'During Equalizer APO setup, select your playback device(s) in EAPOs Device Selector when prompted.';

  InstallEapoButton := TNewButton.Create(EapoPage);
  InstallEapoButton.Parent := EapoPage.Surface;
  InstallEapoButton.Left := 0;
  InstallEapoButton.Top := EapoDescLabel.Top + EapoDescLabel.Height + ScaleY(8);
  InstallEapoButton.Width := ScaleX(170);
  InstallEapoButton.Height := ScaleY(28);
  InstallEapoButton.Caption := 'Install Equalizer APO';
  InstallEapoButton.OnClick := @OnInstallEapoButtonClick;

  RecheckEapoButton := TNewButton.Create(EapoPage);
  RecheckEapoButton.Parent := EapoPage.Surface;
  RecheckEapoButton.Left := InstallEapoButton.Left + InstallEapoButton.Width + ScaleX(10);
  RecheckEapoButton.Top := InstallEapoButton.Top;
  RecheckEapoButton.Width := ScaleX(90);
  RecheckEapoButton.Height := ScaleY(28);
  RecheckEapoButton.Caption := 'Re-check';
  RecheckEapoButton.OnClick := @OnRecheckEapoButtonClick;

EapoStatusLabel := TLabel.Create(EapoPage);
  EapoStatusLabel.Parent := EapoPage.Surface;
  EapoStatusLabel.Left := 0;
  EapoStatusLabel.Top := InstallEapoButton.Top + InstallEapoButton.Height + ScaleY(14);
  EapoStatusLabel.Width := EapoPage.SurfaceWidth;
  EapoStatusLabel.Height := ScaleY(72);
  EapoStatusLabel.AutoSize := False;
  EapoStatusLabel.WordWrap := True;
  EapoStatusLabel.Transparent := True;
  EapoStatusLabel.Font.Style := [fsBold];

  SkipEapoCheckBox := TNewCheckBox.Create(EapoPage);
  SkipEapoCheckBox.Parent := EapoPage.Surface;
  SkipEapoCheckBox.Left := 0;
  SkipEapoCheckBox.Top := EapoStatusLabel.Top + EapoStatusLabel.Height + ScaleY(12);
  SkipEapoCheckBox.Width := EapoPage.SurfaceWidth;
  SkipEapoCheckBox.Height := ScaleY(22);
  SkipEapoCheckBox.Caption := 'Continue without Equalizer APO (install anyway)';
  SkipEapoCheckBox.Checked := False;
  SkipEapoCheckBox.OnClick := @OnSkipEapoCheckBoxClick;
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := False;
  if PageID = EapoPage.ID then
  begin
    // Skip EAPO gate if already installed or during silent installs
    if WizardSilent or IsEapoInstalled() then
      Result := True;
  end;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = EapoPage.ID then
  begin
    WizardForm.BackButton.Visible := False;
    UpdateEapoPageState();

    // Auto-launch bundled Equalizer APO installer once when reaching the gate page
    if (not EapoAutoLaunched) and (not IsEapoInstalled()) then
    begin
      EapoAutoLaunched := True;
      WizardForm.Update;
      RunEapoInstaller();
    end;
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if CurPageID = EapoPage.ID then
  begin
    if (not IsEapoInstalled()) and (not SkipEapoCheckBox.Checked) then
    begin
      MsgBox(
        'Equalizer APO is not installed. Please install Equalizer APO first, or check "Continue without Equalizer APO (install anyway)" to proceed.',
        mbInformation,
        MB_OK);
      Result := False;
    end;
  end
  else if CurPageID = wpFinished then
  begin
    SuppressibleMsgBox(
      'If you can''t hear anything after installing, please restart your computer to restore audio.',
      mbInformation,
      MB_OK,
      IDOK);
  end;
end;

procedure RemoveProperHushIncludeFromConfig(const ConfigTxtPath: String);
var
  Lines: TArrayOfString;
  Filtered: TArrayOfString;
  I, OutCount: Integer;
  Changed: Boolean;
begin
  if not FileExists(ConfigTxtPath) then
    Exit;
  if not LoadStringsFromFile(ConfigTxtPath, Lines) then
    Exit;

  SetArrayLength(Filtered, GetArrayLength(Lines));
  OutCount := 0;
  Changed := False;

  for I := 0 to GetArrayLength(Lines) - 1 do
  begin
    if CompareText(Trim(Lines[I]), 'Include: ProperHush_Active.txt') = 0 then
    begin
      Changed := True;
    end
    else
    begin
      Filtered[OutCount] := Lines[I];
      OutCount := OutCount + 1;
    end;
  end;

  if Changed then
  begin
    SetArrayLength(Filtered, OutCount);
    SaveStringsToUTF8FileWithoutBOM(ConfigTxtPath, Filtered, False);
  end;
end;

function HasUserDataToRemove(): Boolean;
var
  EapoConfigDir: String;
begin
  Result :=
    DirExists(ExpandConstant('{localappdata}\ProperHush')) or
    FileExists(ExpandConstant('{app}\ProperHushSettings.json')) or
    DirExists(ExpandConstant('{commonappdata}\ProperHush'));

  if (not Result) and FindEapoConfigDir(EapoConfigDir) then
  begin
    Result :=
      FileExists(AddBackslash(EapoConfigDir) + 'ProperHush_Active.txt') or
      DirExists(AddBackslash(EapoConfigDir) + 'ProperHush');
  end;
end;

procedure CleanupUserData();
var
  LocalDataDir: String;
  ProgramDataDir: String;
  FallbackSettingsFile: String;
  EapoConfigDir: String;
begin
  LocalDataDir := ExpandConstant('{localappdata}\ProperHush');
  ProgramDataDir := ExpandConstant('{commonappdata}\ProperHush');
  FallbackSettingsFile := ExpandConstant('{app}\ProperHushSettings.json');

  if DirExists(LocalDataDir) then
    DelTree(LocalDataDir, True, True, True);

  if FileExists(FallbackSettingsFile) then
    DeleteFile(FallbackSettingsFile);

  if DirExists(ProgramDataDir) then
    DelTree(ProgramDataDir, True, True, True);

  if FindEapoConfigDir(EapoConfigDir) then
  begin
    RemoveProperHushIncludeFromConfig(AddBackslash(EapoConfigDir) + 'config.txt');

    if FileExists(AddBackslash(EapoConfigDir) + 'ProperHush_Active.txt') then
      DeleteFile(AddBackslash(EapoConfigDir) + 'ProperHush_Active.txt');

    if DirExists(AddBackslash(EapoConfigDir) + 'ProperHush') then
      DelTree(AddBackslash(EapoConfigDir) + 'ProperHush', True, True, True);
  end;

  RemoveDir(ExpandConstant('{app}'));
end;

function TryFindEapoUninstallerInRoot(const RootKey: Integer; var UninstallerPath: String): Boolean;
var
  SubKeys: TArrayOfString;
  I: Integer;
  SubKeyPath: String;
  DisplayName: String;
  UninstallStr: String;
  InstallLoc: String;
  Candidate: String;
begin
  Result := False;
  if not RegGetSubkeyNames(RootKey, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall', SubKeys) then
    Exit;

  for I := 0 to GetArrayLength(SubKeys) - 1 do
  begin
    SubKeyPath := 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\' + SubKeys[I];
    if RegQueryStringValue(RootKey, SubKeyPath, 'DisplayName', DisplayName) then
    begin
      DisplayName := Lowercase(DisplayName);
      if (Pos('equalizer apo', DisplayName) > 0) or (Pos('equalizerapo', DisplayName) > 0) then
      begin
        if RegQueryStringValue(RootKey, SubKeyPath, 'UninstallString', UninstallStr) then
        begin
          Candidate := RemoveQuotes(Trim(UninstallStr));
          if (Candidate <> '') and FileExists(Candidate) then
          begin
            UninstallerPath := Candidate;
            Result := True;
            Exit;
          end;
        end;

        if RegQueryStringValue(RootKey, SubKeyPath, 'InstallLocation', InstallLoc) then
        begin
          InstallLoc := RemoveBackslashUnlessRoot(Trim(InstallLoc));
          if InstallLoc <> '' then
          begin
            Candidate := AddBackslash(InstallLoc) + 'Uninstall.exe';
            if FileExists(Candidate) then
            begin
              UninstallerPath := Candidate;
              Result := True;
              Exit;
            end;
          end;
        end;
      end;
    end;
  end;
end;

function FindEapoUninstaller(var UninstallerPath: String): Boolean;
var
  EapoConfigDir: String;
  InstallDir: String;
  Candidate: String;
begin
  if TryFindEapoUninstallerInRoot(HKLM64, UninstallerPath) or
     TryFindEapoUninstallerInRoot(HKLM32, UninstallerPath) or
     TryFindEapoUninstallerInRoot(HKCU, UninstallerPath) then
  begin
    Result := True;
    Exit;
  end;

  if FindEapoConfigDir(EapoConfigDir) then
  begin
    InstallDir := ExtractFileDir(RemoveBackslashUnlessRoot(EapoConfigDir));
    if InstallDir <> '' then
    begin
      Candidate := AddBackslash(InstallDir) + 'Uninstall.exe';
      if FileExists(Candidate) then
      begin
        UninstallerPath := Candidate;
        Result := True;
        Exit;
      end;
    end;
  end;

  Result := False;
end;

function IsProperHushRunning(): Boolean;
begin
  Result :=
    CheckForMutexes('Local\ProperHush_SingleInstance') or
    (FindWindowByWindowName('ProperHush_LifecycleWindow') <> 0);
end;

procedure CloseRunningProperHush();
var
  LifecycleWnd: HWND;
  ResultCode: Integer;
  Attempts: Integer;
begin
  LifecycleWnd := FindWindowByWindowName('ProperHush_LifecycleWindow');
  if LifecycleWnd <> 0 then
  begin
    PostMessage(LifecycleWnd, ProperHushWmClose, 0, 0);

    Attempts := 0;
    while IsProperHushRunning() and (Attempts < 30) do
    begin
      Sleep(100);
      Attempts := Attempts + 1;
    end;
  end;

  if (LifecycleWnd = 0) or IsProperHushRunning() then
  begin
    if not Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#MyAppExeName}', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
      Exec(ExpandConstant('{cmd}'), '/C taskkill /F /IM {#MyAppExeName}', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);

    Attempts := 0;
    while IsProperHushRunning() and (Attempts < 30) do
    begin
      Sleep(100);
      Attempts := Attempts + 1;
    end;
  end;
end;

procedure ResetEapoActiveFilterFile();
var
  EapoConfigDir: String;
  ActiveFilePath: String;
begin
  if FindEapoConfigDir(EapoConfigDir) then
  begin
    ActiveFilePath := AddBackslash(EapoConfigDir) + 'ProperHush_Active.txt';
    if FileExists(ActiveFilePath) then
      SaveStringToFile(ActiveFilePath, '# ProperHush - Off' + #13#10, False);
  end;
end;

function GetAppsSettingsPath(): String;
var
  Version: TWindowsVersion;
begin
  GetWindowsVersionEx(Version);
  if (Version.Major > 10) or ((Version.Major = 10) and (Version.Build >= 22000)) then
    Result := 'Windows Settings > Apps > Installed apps'
  else
    Result := 'Windows Settings > Apps > Apps & features';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  EapoUninstaller: String;
  ResultCode: Integer;
  RemovedUserData: Boolean;
begin
  if CurUninstallStep = usAppMutexCheck then
  begin
    CloseRunningProperHush();
    ProperHushClosedForUninstall := True;
  end
  else if CurUninstallStep = usUninstall then
  begin
    if (not ProperHushClosedForUninstall) or IsProperHushRunning() then
    begin
      CloseRunningProperHush();
      ProperHushClosedForUninstall := True;
    end;
  end
  else if CurUninstallStep = usPostUninstall then
  begin
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'ProperHush');

    RemovedUserData := False;
    if HasUserDataToRemove() then
    begin
      if SuppressibleMsgBox(
        'Do you want to remove your ProperHush settings and all remaining application data?' + #13#10#13#10 +
        'Select "Yes" to remove everything, or "No" to keep your settings for a future reinstall.',
        mbConfirmation,
        MB_YESNO or MB_DEFBUTTON2,
        IDNO) = IDYES then
      begin
        CleanupUserData();
        RemovedUserData := True;
      end;
    end;

    if not RemovedUserData then
      ResetEapoActiveFilterFile();
  end
  else if CurUninstallStep = usDone then
  begin
    if IsEapoInstalled() then
    begin
      if FindEapoUninstaller(EapoUninstaller) then
      begin
        if SuppressibleMsgBox(
          'Equalizer APO is still installed on this system.' + #13#10#13#10 +
          'Do you want to launch the Equalizer APO uninstaller now? (Select "No" if other audio apps use Equalizer APO.)',
          mbConfirmation,
          MB_YESNO or MB_DEFBUTTON2,
          IDNO) = IDYES then
        begin
          if not Exec(EapoUninstaller, '', '', SW_SHOWNORMAL, ewNoWait, ResultCode) then
          begin
            SuppressibleMsgBox(
              'Failed to launch the Equalizer APO uninstaller automatically (' + SysErrorMessage(ResultCode) + ').' + #13#10 +
              'Please uninstall Equalizer APO manually from ' + GetAppsSettingsPath() + '.',
              mbInformation,
              MB_OK,
              IDOK);
          end;
        end;
      end
      else
      begin
        SuppressibleMsgBox(
          'Equalizer APO is still installed on this system and could not be uninstalled automatically.' + #13#10 +
          'If you no longer need it, remove it manually via ' + GetAppsSettingsPath() + '.',
          mbInformation,
          MB_OK,
          IDOK);
      end;
    end;
  end;
end;