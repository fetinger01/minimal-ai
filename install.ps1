# Builds Minimal AI as a single exe and installs it for the current user (no admin needed).
#   publish -> %LOCALAPPDATA%\Programs\MinimalAI\MinimalAi.exe  +  Start Menu shortcut
$ErrorActionPreference = "Stop"
$proj = $PSScriptRoot
$dotnet = Join-Path $env:LOCALAPPDATA "Microsoft\dotnet\dotnet.exe"
if (-not (Test-Path $dotnet)) { $dotnet = "dotnet" }
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"; $env:DOTNET_NOLOGO = "1"
& $dotnet publish (Join-Path $proj "MinimalAi.csproj") -c Release -o (Join-Path $proj "publish")
if ($LASTEXITCODE -ne 0) { throw "publish failed" }
$dest = Join-Path $env:LOCALAPPDATA "Programs\MinimalAI"
New-Item -ItemType Directory -Force $dest | Out-Null
Get-Process MinimalAi -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Copy-Item (Join-Path $proj "publish\MinimalAi.exe") (Join-Path $dest "MinimalAi.exe") -Force
$startMenu = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs"
$shell = New-Object -ComObject WScript.Shell
$lnk = $shell.CreateShortcut((Join-Path $startMenu "Minimal AI.lnk"))
$lnk.TargetPath = Join-Path $dest "MinimalAi.exe"
$lnk.WorkingDirectory = $dest
$lnk.IconLocation = (Join-Path $dest "MinimalAi.exe") + ",0"
$lnk.Description = "A window onto the web assistants you already use"
$lnk.Save()
Write-Host "Installed: $dest\MinimalAi.exe"
Write-Host "Shortcut:  $startMenu\Minimal AI.lnk"
