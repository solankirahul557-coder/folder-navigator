# Builds FolderNavigator.exe with the C# compiler that ships with Windows (no installs needed),
# then installs a copy in %LOCALAPPDATA%\Programs\FolderNavigator and starts it from there.
# The installed copy is the one "Start with Windows" launches (via a shortcut in the Startup folder).
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
Set-Location $PSScriptRoot
Get-Process FolderNavigator -ErrorAction SilentlyContinue | Stop-Process -Force
& $csc /nologo /target:winexe /optimize+ /out:FolderNavigator.exe `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll FolderNavigator.cs
if ($LASTEXITCODE -ne 0) { exit 1 }

$dest = Join-Path $env:LOCALAPPDATA "Programs\FolderNavigator"
New-Item -ItemType Directory -Force $dest | Out-Null
Copy-Item .\FolderNavigator.exe $dest -Force
Start-Process (Join-Path $dest "FolderNavigator.exe")
