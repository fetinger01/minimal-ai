; Minimal AI installer, for Inno Setup 6 (6.3 or later recommended; 6.2 is the minimum).
;
; One installer per architecture. scripts\build.ps1 passes all of these:
;   ISCC /DArch=x64   /DAppVersion=1.0.0 /DAppVersionNumeric=1.0.0 installer\MinimalAi.iss
;   ISCC /DArch=arm64 /DAppVersion=1.0.0 /DAppVersionNumeric=1.0.0 installer\MinimalAi.iss
; Optional: /DPublishDir=<folder holding MinimalAi.exe> /DOutputDir=<folder for the setup file>
;
; What it does:
;   - installs for the current user only, without admin rights, to %LOCALAPPDATA%\Programs\Minimal AI
;   - adds a Start menu entry and writes nothing else to the registry but its own uninstall entry
;   - opens Minimal AI at the end
;   - downloads and runs Microsoft's .NET Desktop Runtime 10 installer when that runtime is missing;
;     Microsoft installs the runtime for all users, so Windows asks for administrator approval for that step
;   - uninstalls the program, the shortcut and its uninstall entry, closing the installed copy first if it
;     is running; the runtime stays, and so does %LOCALAPPDATA%\MinimalAI, which holds the remembered tabs
;     and the sign-ins, until the user deletes that folder
;   - does not install the Microsoft Edge WebView2 Runtime: it is part of Windows 11 and reaches
;     Windows 10 through Windows Update, and the app says so in its window where it is missing
;
; Silent install:   MinimalAi-Setup-x64.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART
; Silent uninstall: "%LOCALAPPDATA%\Programs\Minimal AI\unins000.exe" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART

#if VER < EncodeVer(6, 2, 0)
  #error Inno Setup 6.2 or later is required.
#endif

#ifndef Arch
  #define Arch "x64"
#endif
#if Arch != "x64" && Arch != "arm64"
  #error Pass /DArch=x64 or /DArch=arm64.
#endif

#ifndef AppVersion
  #define AppVersion "0.0.0-dev"
#endif
#ifndef AppVersionNumeric
  #define AppVersionNumeric "0.0.0"
#endif

#define RepoRoot SourcePath + ".."
#ifndef PublishDir
  #define PublishDir RepoRoot + "\dist\publish\" + Arch
#endif
#ifndef OutputDir
  #define OutputDir RepoRoot + "\dist\release"
#endif

; Inno Setup AppId. The x64 and Arm64 installers share it on purpose: installing the other
; architecture upgrades in place, so a PC never ends up with two entries, two shortcuts or two
; uninstall entries. Windows keeps the uninstall entry under {E7C48A5D-1D77-4099-AFD9-6BB303D9DC49}_is1,
; the ProductCode a winget manifest would name. Never change it.
#define AppGuid "{{E7C48A5D-1D77-4099-AFD9-6BB303D9DC49}"

; Microsoft's permanent link to the newest .NET 10 Windows Desktop Runtime installer for this
; architecture. It follows the aka.ms scheme Microsoft's own dotnet-install.ps1 builds in
; Get-AkaMSDownloadLink, https://aka.ms/dotnet/<channel>/<product>-win-<arch><ext>
; (https://github.com/dotnet/install-scripts/blob/main/src/dotnet-install.ps1), and resolves to the
; latest 10.0.x file in the official release metadata,
; https://github.com/dotnet/core/blob/main/release-notes/10.0/releases.json, for example
; https://builds.dotnet.microsoft.com/dotnet/WindowsDesktop/10.0.10/windowsdesktop-runtime-10.0.10-win-x64.exe
; Switches /install /quiet /passive /norestart: https://learn.microsoft.com/dotnet/core/install/windows
#define RuntimeUrl "https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-" + Arch + ".exe"

; x64compatible (Inno Setup 6.3+) also lets the x64 build install on Arm64 Windows 11.
#if VER >= EncodeVer(6, 3, 0)
  #define X64Arch "x64compatible"
#else
  #define X64Arch "x64"
#endif
#if Arch == "arm64"
  #define ArchId "arm64"
#else
  #define ArchId X64Arch
#endif

[Setup]
AppId={#AppGuid}
AppName=Minimal AI
AppVersion={#AppVersion}
AppVerName=Minimal AI {#AppVersion}
AppPublisher=Federico Etinger
AppPublisherURL=https://minimalsoftware.org
AppSupportURL=https://github.com/fetinger01/minimal-ai/issues
AppUpdatesURL=https://github.com/fetinger01/minimal-ai/releases
AppCopyright=Copyright (c) 2026 Federico Etinger
VersionInfoVersion={#AppVersionNumeric}
VersionInfoTextVersion={#AppVersion}
VersionInfoProductName=Minimal AI
VersionInfoProductTextVersion={#AppVersion}
VersionInfoDescription=Minimal AI Setup
VersionInfoCompany=Federico Etinger
VersionInfoCopyright=Copyright (c) 2026 Federico Etinger
PrivilegesRequired=lowest
DefaultDirName={autopf}\Minimal AI
DisableDirPage=yes
AlwaysShowDirOnReadyPage=yes
DisableProgramGroupPage=yes
ArchitecturesAllowed={#ArchId}
ArchitecturesInstallIn64BitMode={#ArchId}
MinVersion=10.0.19041
CloseApplications=yes
RestartApplications=no
UninstallDisplayName=Minimal AI
UninstallDisplayIcon={app}\MinimalAi.exe
OutputDir={#OutputDir}
OutputBaseFilename=MinimalAi-Setup-{#Arch}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
#if FileExists(RepoRoot + "\app.ico")
SetupIconFile={#RepoRoot}\app.ico
#endif

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "{#PublishDir}\MinimalAi.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#RepoRoot}\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "{#RepoRoot}\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; DestName: "THIRD-PARTY-NOTICES.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Minimal AI"; Filename: "{app}\MinimalAi.exe"; Comment: "A window onto the web assistants you already use"

[Run]
Filename: "{app}\MinimalAi.exe"; Description: "{cm:LaunchProgram,Minimal AI}"; Flags: nowait postinstall skipifsilent; Check: RuntimeReady

[Code]
const
  RuntimeName = 'Microsoft .NET Desktop Runtime 10 ({#Arch})';
  RuntimeUrl = '{#RuntimeUrl}';
  RuntimeFile = 'windowsdesktop-runtime-10-win-{#Arch}.exe';
  RuntimeHelpUrl = 'https://dotnet.microsoft.com/download/dotnet/10.0';

var
  DownloadPage: TDownloadWizardPage;
  RuntimeNeeded: Boolean;   // decided once, when Setup starts
  RuntimeHandled: Boolean;  // download and install already attempted

// ---- Detecting the runtime ------------------------------------------------------------

// The folder holding this architecture's .NET, found the way the .NET host finds it: the
// registered install location first, which lives in the 32-bit registry view
// (https://github.com/dotnet/designs/blob/main/accepted/2020/install-locations.md), then the
// default folder. On Arm64 Windows, x64 .NET lives in its own dotnet\x64 folder.
function DotNetRoot(): String;
var
  Location: String;
begin
  if RegQueryStringValue(HKLM32, 'SOFTWARE\dotnet\Setup\InstalledVersions\{#Arch}', 'InstallLocation', Location)
     and (Location <> '') then
    Result := RemoveBackslashUnlessRoot(Location)
  else if ('{#Arch}' = 'x64') and IsArm64 then
    Result := ExpandConstant('{commonpf64}\dotnet\x64')
  else
    Result := ExpandConstant('{commonpf64}\dotnet');
end;

// True when Parent holds a released, non-preview version folder whose name starts with Prefix.
function HasReleaseFolder(const Parent, Prefix: String): Boolean;
var
  FindRec: TFindRec;
begin
  Result := False;
  if FindFirst(AddBackslash(Parent) + Prefix + '*', FindRec) then
  begin
    try
      repeat
        if ((FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0) and (Pos('-', FindRec.Name) = 0) then
          Result := True;
      until Result or not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;
end;

function DesktopRuntimeInstalled(): Boolean;
var
  Root: String;
begin
  Root := DotNetRoot();
  Result := HasReleaseFolder(Root + '\shared\Microsoft.WindowsDesktop.App', '10.') and
            HasReleaseFolder(Root + '\shared\Microsoft.NETCore.App', '10.');
end;

// Check function for the "Launch Minimal AI" box on the last page.
function RuntimeReady(): Boolean;
begin
  Result := DesktopRuntimeInstalled();
end;

// ---- Installing the runtime -----------------------------------------------------------

procedure WarnRuntimeMissing(const Reason: String);
begin
  Log('.NET Desktop Runtime not installed: ' + Reason);
  SuppressibleMsgBox(Reason + #13#10#13#10 +
    'Minimal AI will be installed, but it will not start until the ' + RuntimeName +
    ' is installed. Get it from ' + RuntimeHelpUrl + ', or run this setup again.',
    mbInformation, MB_OK, IDOK);
end;

// 1602 and 1223 mean the user cancelled or declined the Windows permission prompt; the two
// negative values are the same results as HRESULTs, which the runtime's installer may return.
function IsCancelCode(Code: Integer): Boolean;
begin
  Result := (Code = 1602) or (Code = 1223) or (Code = -2147023294) or (Code = -2147023673);
end;

procedure RunRuntimeInstaller();
var
  Installer, Params: String;
  Code: Integer;
begin
  Installer := ExpandConstant('{tmp}\' + RuntimeFile);
  if WizardSilent then
    Params := '/install /quiet /norestart'
  else
    Params := '/install /passive /norestart';
  Log('Running ' + Installer + ' ' + Params);
  // The runtime installs for all users, so its own installer asks Windows for permission.
  // Windows shows Microsoft Corporation as the verified publisher on that prompt.
  if not ShellExec('', Installer, Params, '', SW_SHOW, ewWaitUntilTerminated, Code) then
    WarnRuntimeMissing('The runtime installer could not start: ' + SysErrorMessage(Code))
  else if IsCancelCode(Code) then
    WarnRuntimeMissing('The runtime installation was cancelled.')
  else if (Code <> 0) and (Code <> 3010) and (Code <> 1641) then
    WarnRuntimeMissing(Format('The runtime installer stopped with exit code %d.', [Code]))
  else if not DesktopRuntimeInstalled() then
    WarnRuntimeMissing('The runtime installer finished, but the runtime was not found afterwards.')
  else
    Log('.NET Desktop Runtime installed, exit code ' + IntToStr(Code));
end;

// ---- Setup events ---------------------------------------------------------------------

function OnDownloadProgress(const Url, FileName: String; const Progress, ProgressMax: Int64): Boolean;
begin
  Result := True;
end;

function InitializeSetup(): Boolean;
begin
  RuntimeNeeded := not DesktopRuntimeInstalled();
  if RuntimeNeeded then
    Log(RuntimeName + ' not found in ' + DotNetRoot() + '; it will be downloaded from ' + RuntimeUrl)
  else
    Log(RuntimeName + ' found in ' + DotNetRoot());
  Result := True;
end;

procedure InitializeWizard();
begin
  DownloadPage := CreateDownloadPage(SetupMessage(msgWizardPreparing), SetupMessage(msgPreparingDesc), @OnDownloadProgress);
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo,
  MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
begin
  Result := MemoDirInfo;
  if RuntimeNeeded then
    Result := Result + NewLine + NewLine + 'Also needed, downloaded from Microsoft:' + NewLine + Space + RuntimeName;
end;

// Interactive installs: after Install is pressed, download the runtime with a progress bar and
// run its installer from the same page.
function NextButtonClick(CurPageID: Integer): Boolean;
var
  Downloaded: Boolean;
begin
  Result := True;
  if (CurPageID <> wpReady) or (not RuntimeNeeded) or RuntimeHandled or WizardSilent then
    Exit;
  RuntimeHandled := True;
  Downloaded := False;
  DownloadPage.Clear;
  DownloadPage.Add(RuntimeUrl, RuntimeFile, '');
  DownloadPage.AbortButton.Visible := True;
  DownloadPage.Show;
  try
    try
      DownloadPage.Download;
      Downloaded := True;
    except
      if DownloadPage.AbortedByUser then
      begin
        // Stopped on purpose: back to the Ready page with nothing installed. Install starts over.
        Log('The runtime download was stopped by the user.');
        RuntimeHandled := False;
        Result := False;
      end
      else
        WarnRuntimeMissing('The runtime was not downloaded: ' + GetExceptionMessage);
    end;
    if Downloaded then
    begin
      DownloadPage.AbortButton.Visible := False;
      DownloadPage.SetText('Installing the ' + RuntimeName + '...', 'Windows may ask for permission to install it.');
      DownloadPage.ProgressBar.Style := npbstMarquee;
      RunRuntimeInstaller();
    end;
  finally
    DownloadPage.Hide;
  end;
end;

// Silent installs, and any install that skipped the page above: download and install here.
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if (not RuntimeNeeded) or RuntimeHandled then
    Exit;
  RuntimeHandled := True;
  try
    DownloadTemporaryFile(RuntimeUrl, RuntimeFile, '', @OnDownloadProgress);
  except
    WarnRuntimeMissing('Setup could not download the runtime: ' + GetExceptionMessage);
    Exit;
  end;
  RunRuntimeInstaller();
end;

// ---- Uninstalling ---------------------------------------------------------------------

// True while the installed MinimalAi.exe is running: Windows then refuses to open it for writing.
function AppRunning(): Boolean;
var
  Stream: TFileStream;
begin
  Result := False;
  if not FileExists(ExpandConstant('{app}\MinimalAi.exe')) then
    Exit;
  try
    Stream := TFileStream.Create(ExpandConstant('{app}\MinimalAi.exe'), fmOpenReadWrite or fmShareExclusive);
    Stream.Free;
  except
    Result := True;
  end;
end;

// Ends the processes of the installed copy, and only of that copy: a portable MinimalAi.exe in
// another folder is left alone. Text typed into a page and not sent is lost, as it is when a
// browser closes. Backslash and apostrophe are the escape and quote characters of the query
// language, so both are escaped in the path.
procedure CloseApp();
var
  Path: String;
  Locator, Services, Processes, Process: Variant;
  I: Integer;
begin
  Path := ExpandConstant('{app}\MinimalAi.exe');
  StringChangeEx(Path, '\', '\\', True);
  StringChangeEx(Path, '''', '\''', True);
  try
    Locator := CreateOleObject('WbemScripting.SWbemLocator');
    Services := Locator.ConnectServer('.', 'root\CIMV2');
    Processes := Services.ExecQuery('SELECT * FROM Win32_Process WHERE ExecutablePath = ''' + Path + '''');
    for I := 0 to Processes.Count - 1 do
    begin
      // One at a time: a window the user closed in the meantime must not keep the others from being ended.
      try
        Process := Processes.ItemIndex(I);
        Process.Terminate(0);
      except
        Log('A Minimal AI process could not be ended: ' + GetExceptionMessage);
      end;
    end;
  except
    Log('Minimal AI could not be closed: ' + GetExceptionMessage);
  end;
end;

// Windows cannot delete a program that is running, and the uninstaller would leave MinimalAi.exe
// behind and still report success. Every exception is caught above: one raised here would stop the
// uninstall.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Tries: Integer;
begin
  if (CurUninstallStep <> usUninstall) or not AppRunning() then
    Exit;
  CloseApp();
  Tries := 0;
  while AppRunning() and (Tries < 30) do
  begin
    Sleep(100);
    Tries := Tries + 1;
  end;
end;
