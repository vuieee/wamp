[Setup]
AppId=VuieeeWamp
AppName=wamp
AppVersion=1.0.0
AppPublisher=vuieee
AppPublisherURL=https://github.com/vuieee/wamp
DefaultDirName={autopf}\wamp
DisableDirPage=auto
DisableProgramGroupPage=yes
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
OutputDir=release
OutputBaseFilename=WampSetup
SetupIconFile=Assets\wamp.ico
UninstallDisplayIcon={app}\wamp.exe
UninstallDisplayName=wamp
ChangesAssociations=yes
CloseApplications=force
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern

[UninstallDelete]
Type: dirifempty; Name: "{app}"

[Files]
Source: "publish\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autoprograms}\wamp"; Filename: "{app}\wamp.exe"

[Registry]
Root: HKA; Subkey: "Software\Classes\wamp.AudioFile\shell\open\command"; ValueType: string; ValueData: """{app}\wamp.exe"" ""%1"""
Root: HKA; Subkey: "Software\Classes\wamp.AudioFile\DefaultIcon"; ValueType: string; ValueData: "{app}\wamp.exe,0"
Root: HKA; Subkey: "Software\Classes\wamp.AudioFile"; ValueType: string; ValueName: "FriendlyTypeName"; ValueData: "Audio File"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\wamp\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "wamp"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\wamp\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "Minimalist Acrylic Audio Player"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "wamp"; ValueData: "Software\wamp\Capabilities"; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\wamp\Capabilities\FileAssociations"; ValueType: string; ValueName: ".flac"; ValueData: "wamp.AudioFile"
Root: HKA; Subkey: "Software\Classes\.flac\OpenWithProgids"; ValueType: string; ValueName: "wamp.AudioFile"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\wamp\Capabilities\FileAssociations"; ValueType: string; ValueName: ".mp3"; ValueData: "wamp.AudioFile"
Root: HKA; Subkey: "Software\Classes\.mp3\OpenWithProgids"; ValueType: string; ValueName: "wamp.AudioFile"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\wamp\Capabilities\FileAssociations"; ValueType: string; ValueName: ".wav"; ValueData: "wamp.AudioFile"
Root: HKA; Subkey: "Software\Classes\.wav\OpenWithProgids"; ValueType: string; ValueName: "wamp.AudioFile"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\wamp\Capabilities\FileAssociations"; ValueType: string; ValueName: ".m4a"; ValueData: "wamp.AudioFile"
Root: HKA; Subkey: "Software\Classes\.m4a\OpenWithProgids"; ValueType: string; ValueName: "wamp.AudioFile"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\wamp\Capabilities\FileAssociations"; ValueType: string; ValueName: ".aac"; ValueData: "wamp.AudioFile"
Root: HKA; Subkey: "Software\Classes\.aac\OpenWithProgids"; ValueType: string; ValueName: "wamp.AudioFile"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\wamp\Capabilities\FileAssociations"; ValueType: string; ValueName: ".wma"; ValueData: "wamp.AudioFile"
Root: HKA; Subkey: "Software\Classes\.wma\OpenWithProgids"; ValueType: string; ValueName: "wamp.AudioFile"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\wamp\Capabilities\FileAssociations"; ValueType: string; ValueName: ".ogg"; ValueData: "wamp.AudioFile"
Root: HKA; Subkey: "Software\Classes\.ogg\OpenWithProgids"; ValueType: string; ValueName: "wamp.AudioFile"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\wamp\Capabilities\FileAssociations"; ValueType: string; ValueName: ".opus"; ValueData: "wamp.AudioFile"
Root: HKA; Subkey: "Software\Classes\.opus\OpenWithProgids"; ValueType: string; ValueName: "wamp.AudioFile"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\wamp\Capabilities\FileAssociations"; ValueType: string; ValueName: ".aiff"; ValueData: "wamp.AudioFile"
Root: HKA; Subkey: "Software\Classes\.aiff\OpenWithProgids"; ValueType: string; ValueName: "wamp.AudioFile"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\wamp\Capabilities\FileAssociations"; ValueType: string; ValueName: ".aif"; ValueData: "wamp.AudioFile"
Root: HKA; Subkey: "Software\Classes\.aif\OpenWithProgids"; ValueType: string; ValueName: "wamp.AudioFile"; ValueData: ""; Flags: uninsdeletevalue

[Run]
Filename: "{app}\wamp.exe"; Description: "Open wamp"; Flags: postinstall nowait skipifsilent
Filename: "{app}"; Description: "Show the installation folder"; Flags: postinstall shellexec skipifsilent unchecked

[Code]
procedure StopWamp;
var
  Code: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/f /t /im wamp.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(1000);
end;

function NextVersionPart(var S: String): Integer;
var
  P: Integer;
begin
  P := Pos('.', S);
  if P > 0 then
  begin
    Result := StrToIntDef(Copy(S, 1, P - 1), 0);
    Delete(S, 1, P);
  end
  else
  begin
    Result := StrToIntDef(S, 0);
    S := '';
  end;
end;

function CompareVersions(const A, B: String): Integer;
var
  SA, SB: String;
  NA, NB: Integer;
begin
  SA := A;
  SB := B;
  while (SA <> '') or (SB <> '') do
  begin
    NA := NextVersionPart(SA);
    NB := NextVersionPart(SB);
    if NA < NB then begin Result := -1; Exit; end;
    if NA > NB then begin Result := 1; Exit; end;
  end;
  Result := 0;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  InstalledVer, NewVer: String;
  Cmp, Code: Integer;
  UninstKey: String;
begin
  UninstKey := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\VuieeeWamp_is1';
  InstalledVer := '';
  if not RegQueryStringValue(HKLM, UninstKey, 'DisplayVersion', InstalledVer) then
    RegQueryStringValue(HKCU, UninstKey, 'DisplayVersion', InstalledVer);

  NewVer := '{#SetupSetting("AppVersion")}';
  if InstalledVer <> '' then
  begin
    Cmp := CompareVersions(NewVer, InstalledVer);
    if Cmp > 0 then
    begin
      if MsgBox('wamp ' + InstalledVer + ' is currently installed.' + #13#10 +
                'Update to wamp ' + NewVer + '?',
                mbConfirmation, MB_YESNO) <> IDYES then
      begin
        Result := 'Update cancelled by user.';
        Exit;
      end;
    end
    else if Cmp < 0 then
    begin
      if MsgBox('A newer version of wamp (' + InstalledVer + ') is already installed.' + #13#10 +
                'This installer is older (' + NewVer + ').' + #13#10#13#10 +
                'Click Yes to downgrade, or No to cancel and open the latest Releases page.',
                mbConfirmation, MB_YESNO) <> IDYES then
      begin
        ShellExecAsOriginalUser('open', 'https://github.com/vuieee/wamp/releases/latest',
                                '', '', SW_SHOWNORMAL, ewNoWait, Code);
        Result := 'Downgrade cancelled by user.';
        Exit;
      end;
    end
    else
    begin
      if MsgBox('wamp ' + InstalledVer + ' is already installed.' + #13#10 +
                'Do you want to reinstall it?',
                mbConfirmation, MB_YESNO) <> IDYES then
      begin
        Result := 'Reinstall cancelled by user.';
        Exit;
      end;
    end;
  end;

  StopWamp;
  Result := '';
end;

function InitializeUninstall: Boolean;
begin
  StopWamp;
  Result := True;
end;

procedure CurStepChanged(Step: TSetupStep);
var
  Code: Integer;
begin
  if (Step = ssDone) and not WizardSilent then
    if MsgBox('Make wamp your default audio player?' + #13#10#13#10 +
              'Windows will open wamp''s settings page. Click "Set default" there.',
              mbConfirmation, MB_YESNO) = IDYES then
      ShellExecAsOriginalUser('open', 'ms-settings:defaultapps?registeredAppMachine=wamp',
                              '', '', SW_SHOWNORMAL, ewNoWait, Code);
end;

// Remove per-user Explorer "Open with" history on uninstall.
procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  Types, Ext, Key, Data: String;
  Names: TArrayOfString;
  I, P: Integer;
begin
  if Step <> usPostUninstall then Exit;
  Types := 'flac mp3 wav m4a aac wma ogg opus aiff aif ';
  while Length(Types) > 0 do
  begin
    P := Pos(' ', Types);
    Ext := Copy(Types, 1, P - 1);
    Delete(Types, 1, P);
    Key := 'Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\.' + Ext;
    RegDeleteValue(HKCU, Key + '\OpenWithProgids', 'wamp.AudioFile');
    if RegGetValueNames(HKCU, Key + '\OpenWithList', Names) then
      for I := 0 to GetArrayLength(Names) - 1 do
        if RegQueryStringValue(HKCU, Key + '\OpenWithList', Names[I], Data) then
          if CompareText(Data, 'wamp.exe') = 0 then
            RegDeleteValue(HKCU, Key + '\OpenWithList', Names[I]);
  end;
  RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\Applications\wamp.exe');
  RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\wamp.AudioFile');
  RegDeleteKeyIncludingSubkeys(HKCU, 'Software\wamp');
end;
