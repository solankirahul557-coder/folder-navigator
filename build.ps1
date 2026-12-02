# Builds FolderNavigator.exe with the C# compiler that ships with Windows (no installs needed),
# then installs a copy in %LOCALAPPDATA%\Programs\FolderNavigator and starts it from there.
# (Windows skips startup programs that live in a OneDrive folder, so the installed copy is the one that runs.)
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
Set-Location $PSScriptRoot
Get-Process FolderNavigator -ErrorAction SilentlyContinue | Stop-Process -Force
& $csc /nologo /target:winexe /optimize+ /out:FolderNavigator.exe `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll FolderNavigator.cs
if ($LASTEXITCODE -ne 0) { exit 1 }

$dest = Join-Path $env:LOCALAPPDATA "Programs\FolderNavigator"
New-Item -ItemType Directory -Force $dest | Out-Null
Copy-Item .\FolderNavigator.exe $dest -Force
$exe = Join-Path $dest "FolderNavigator.exe"

# Keep "Start with Windows" pointing at the installed copy.
$run = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
if (Get-ItemProperty $run -Name FolderNavigator -ErrorAction SilentlyContinue) {
    Set-ItemProperty $run -Name FolderNavigator -Value "`"$exe`""
}
Start-Process $exe
