# Builds FolderNavigator.exe with the C# compiler that ships with Windows (no installs needed).
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
Set-Location $PSScriptRoot
Get-Process FolderNavigator -ErrorAction SilentlyContinue | Stop-Process -Force
& $csc /nologo /target:winexe /optimize+ /out:FolderNavigator.exe `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll FolderNavigator.cs
