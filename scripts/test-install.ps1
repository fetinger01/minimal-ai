<#
.SYNOPSIS
    Installs Minimal AI silently, checks what the installer wrote, opens the installed program,
    uninstalls while that window is still open, and checks that nothing is left but the data folder.

.DESCRIPTION
    Meant for a machine that can be thrown away, such as a CI runner, a container or a virtual machine:
    it installs and removes Minimal AI for the current user.

.PARAMETER WithoutRuntime
    For a machine that never had the .NET Desktop Runtime 10. Setup then has to download and run
    Microsoft's runtime installer, which needs an elevated shell, and the test checks that it did.

.PARAMETER NoWindow
    Skip opening the window, for a machine without a desktop such as a Server Core container.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File scripts\test-install.ps1 -Setup dist\release\MinimalAi-Setup-x64.exe
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $Setup,

    [switch] $WithoutRuntime,

    [switch] $NoWindow
)

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

$Setup = (Resolve-Path -LiteralPath $Setup).Path
$work = Join-Path ([IO.Path]::GetTempPath()) ("minimal-ai-install-test-" + [Guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Path $work -Force | Out-Null
$appDir = Join-Path $env:LOCALAPPDATA 'Programs\Minimal AI'
$exe = Join-Path $appDir 'MinimalAi.exe'
$shortcut = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Minimal AI.lnk'
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{E7C48A5D-1D77-4099-AFD9-6BB303D9DC49}_is1'
$dataDir = Join-Path $env:LOCALAPPDATA 'MinimalAI'
$failures = New-Object System.Collections.Generic.List[string]

function Check([string] $What, [bool] $Ok, [string] $Detail = '') {
    $line = if ($Ok) { "PASS  $What" } else { "FAIL  $What" }
    if ($Detail) { $line += "  [$Detail]" }
    Write-Host $line
    if (-not $Ok) { $failures.Add($What) }
}

function Get-Value([string] $Key, [string] $Name) {
    $item = Get-ItemProperty -LiteralPath $Key -ErrorAction SilentlyContinue
    if ($item -and $item.PSObject.Properties[$Name]) { return $item.PSObject.Properties[$Name].Value }
    return $null
}

function Invoke-AndWait([string] $File, [string[]] $Arguments) {
    $process = Start-Process -FilePath $File -ArgumentList $Arguments -PassThru
    if (-not $process.WaitForExit(15 * 60 * 1000)) {
        $process.Kill()
        throw "$File did not finish within 15 minutes."
    }
    return $process.ExitCode
}

function Show-Log([string] $Path, [int] $Tail = 80) {
    if (Test-Path -LiteralPath $Path) {
        Write-Host "---- last lines of $Path"
        Get-Content -LiteralPath $Path -Tail $Tail | ForEach-Object { Write-Host "    $_" }
    }
}

# The windows a process shows, front to back: each one's title, and whether another window owns it.
# The program's own MainWindowTitle is not enough here. A first start drops the list of assistants
# from the plus, and that list is a window of its own without a title. Where the program was not
# brought to the front by a person's click, as in this test, Windows gives the list no owner and
# puts it in front, so MainWindowTitle answers with the list's empty title.
function Get-ShownWindows([int] $ProcessId) {
    if (-not ('InstallTestWindows' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public sealed class InstallTestWindow
{
    public string Title;
    public bool Owned;
}

public static class InstallTestWindows
{
    private delegate bool Each(IntPtr window, IntPtr unused);

    [DllImport("user32.dll")] private static extern bool EnumWindows(Each each, IntPtr unused);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint which);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int room);

    public static InstallTestWindow[] Shown(int processId)
    {
        List<InstallTestWindow> found = new List<InstallTestWindow>();
        EnumWindows(delegate(IntPtr window, IntPtr unused)
        {
            uint owner;
            GetWindowThreadProcessId(window, out owner);
            if (owner != (uint)processId || !IsWindowVisible(window)) return true;
            StringBuilder text = new StringBuilder(256);
            GetWindowText(window, text, text.Capacity);
            InstallTestWindow one = new InstallTestWindow();
            one.Title = text.ToString();
            one.Owned = GetWindow(window, 4) != IntPtr.Zero;   // 4 is GW_OWNER
            found.Add(one);
            return true;
        }, IntPtr.Zero);
        return found.ToArray();
    }
}
'@
    }
    return , [InstallTestWindows]::Shown($ProcessId)
}

$program = $null
try {
    Write-Host "Setup: $Setup"
    Write-Host "Windows: $([Environment]::OSVersion.VersionString); user $([Security.Principal.WindowsIdentity]::GetCurrent().Name)"
    if (Test-Path -LiteralPath $appDir) { throw "$appDir already exists. This test is for a machine without Minimal AI." }

    $desktopRuntimes = Join-Path $env:ProgramFiles 'dotnet\shared\Microsoft.WindowsDesktop.App'
    $present = @(Get-ChildItem -LiteralPath $desktopRuntimes -Directory -Filter '10.*' -ErrorAction SilentlyContinue | Where-Object { $_.Name -notmatch '-' })
    Write-Host ".NET Desktop Runtime 10 here: $(if ($present.Count) { ($present | ForEach-Object { $_.Name }) -join ', ' } else { 'none' })"
    if ($WithoutRuntime -and $present.Count -gt 0) { throw '-WithoutRuntime is for a machine that never had the .NET Desktop Runtime 10; this one has it.' }
    if (-not $WithoutRuntime -and $present.Count -eq 0) { throw 'This machine has no .NET Desktop Runtime 10. Pass -WithoutRuntime to check that Setup installs it.' }

    # ---- install ----------------------------------------------------------------------------
    $setupLog = Join-Path $work 'setup.log'
    $code = Invoke-AndWait $Setup @('/SP-', '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=`"$setupLog`"")
    Check 'Setup finishes with exit code 0' ($code -eq 0) "exit code $code"
    $logText = if (Test-Path -LiteralPath $setupLog) { Get-Content -LiteralPath $setupLog -Raw } else { '' }
    if (Test-Path -LiteralPath $setupLog) {
        Write-Host 'What Setup logged about the runtime:'
        Select-String -LiteralPath $setupLog -Pattern 'Runtime|runtime|Running |ownload' | ForEach-Object { Write-Host "    $($_.Line)" }
    }
    if ($WithoutRuntime) {
        Check 'Setup saw that the runtime was missing' ($logText -match 'not found in') ''
        Check 'Setup ran the runtime installer from Microsoft' ($logText -match 'Running .*windowsdesktop-runtime-10-win-') ''
        Check 'Setup found the runtime afterwards' ($logText -match '\.NET Desktop Runtime installed, exit code') ''
        $now = @(Get-ChildItem -LiteralPath $desktopRuntimes -Directory -Filter '10.*' -ErrorAction SilentlyContinue)
        Check 'The runtime is on the machine now' ($now.Count -gt 0) (($now | ForEach-Object { $_.Name }) -join ', ')
    }
    else {
        Check 'Setup found the runtime and downloaded nothing' (($logText -match 'found in') -and ($logText -notmatch 'will be downloaded')) ''
    }

    foreach ($name in 'MinimalAi.exe', 'LICENSE.txt', 'THIRD-PARTY-NOTICES.txt', 'unins000.exe') {
        Check "Installed: $name" (Test-Path -LiteralPath (Join-Path $appDir $name))
    }
    $extra = @(Get-ChildItem -LiteralPath $appDir -Force | Where-Object { $_.Name -notin 'MinimalAi.exe', 'LICENSE.txt', 'THIRD-PARTY-NOTICES.txt', 'unins000.exe', 'unins000.dat', 'unins000.msg' })
    Check 'Nothing else in the program folder' ($extra.Count -eq 0) (($extra | ForEach-Object { $_.Name }) -join ', ')
    Check 'Start menu shortcut' (Test-Path -LiteralPath $shortcut)

    Check 'Installed apps entry' ((Get-Value $uninstallKey 'DisplayName') -eq 'Minimal AI') "version $(Get-Value $uninstallKey 'DisplayVersion')"
    $version = (Get-Item -LiteralPath $exe).VersionInfo
    Write-Host "MinimalAi.exe: product '$($version.ProductName)', version $($version.ProductVersion), $([math]::Round((Get-Item -LiteralPath $exe).Length / 1MB, 1)) MB"
    Check 'Product name in the file details' ($version.ProductName -eq 'Minimal AI') "$($version.ProductName)"

    # ---- open the window -------------------------------------------------------------------
    # A first start shows one empty window and loads no page, so the test reaches no website.
    if (-not $NoWindow) {
        $program = Start-Process -FilePath $exe -PassThru
        $shown = @()
        $opened = $false
        for ($i = 0; $i -lt 120 -and -not $program.HasExited; $i++) {
            Start-Sleep -Milliseconds 500
            $shown = Get-ShownWindows $program.Id
            $opened = @($shown | Where-Object { $_.Title -eq 'Minimal AI' -and -not $_.Owned }).Count -gt 0
            if ($opened) { break }
        }
        $program.Refresh()
        $list = @($shown | ForEach-Object { "'$($_.Title)'$(if ($_.Owned) { ' owned' })" }) -join ', '
        Check 'The installed program opens its window' $opened "windows shown, front to back: $list; exited: $($program.HasExited)"
        if (-not $program.HasExited) {
            Check 'The program runs from the install folder' ($program.MainModule.FileName -eq $exe) "$($program.MainModule.FileName)"
            Start-Sleep -Seconds 5
            $program.Refresh()
            Check 'The window is still open five seconds later' (-not $program.HasExited)
            Write-Host "Private memory with an empty window: $([math]::Round($program.PrivateMemorySize64 / 1MB)) MB"
        }
    }

    # ---- uninstall with the window still open ------------------------------------------------
    $uninstallLog = Join-Path $work 'uninstall.log'
    $code = Invoke-AndWait (Join-Path $appDir 'unins000.exe') @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', "/LOG=`"$uninstallLog`"")
    Check 'Uninstall finishes with exit code 0' ($code -eq 0) "exit code $code"
    for ($i = 0; $i -lt 40 -and (Test-Path -LiteralPath $appDir); $i++) { Start-Sleep -Milliseconds 250 }
    if ($program) {
        $program.Refresh()
        Check 'Uninstall closed the window it had to remove' $program.HasExited
    }
    Check 'The program folder is gone' (-not (Test-Path -LiteralPath $appDir)) (@(Get-ChildItem -LiteralPath $appDir -Force -ErrorAction SilentlyContinue | ForEach-Object { $_.Name }) -join ', ')
    Check 'The Start menu shortcut is gone' (-not (Test-Path -LiteralPath $shortcut))
    Check "Removed: $uninstallKey" (-not (Test-Path -LiteralPath $uninstallKey))
    # The remembered tabs and the sign-ins are the user's and stay until the user deletes the folder.
    Write-Host "Data folder $dataDir after uninstall: $(if (Test-Path -LiteralPath $dataDir) { 'kept' } else { 'never created' })"
    if (Test-Path -LiteralPath $appDir) { Show-Log $uninstallLog }
}
finally {
    # only the window this test opened; a refusal above must not close anyone's own
    if ($program -and -not $program.HasExited) { try { $program.Kill() } catch { } }
}

Write-Host ''
if ($failures.Count -gt 0) {
    Write-Host "$($failures.Count) check(s) failed:"
    $failures | ForEach-Object { Write-Host "  $_" }
    exit 1
}
Write-Host 'Every check passed.'
