# Builds Pocketbars.exe with the C# compiler that is part of Windows. Nothing to install.
$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
Push-Location $PSScriptRoot
try {
    & "$fw\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /warn:4 /codepage:65001 /out:Pocketbars.exe `
        "/lib:$fw,$fw\WPF" /win32icon:assets\app.ico /win32manifest:app.manifest /resource:src\Theme.xaml,Theme.xaml `
        /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:System.Xaml.dll `
        /r:UIAutomationTypes.dll /r:System.Security.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll `
        src\*.cs
    if ($LASTEXITCODE) { throw "Build failed" }
    Get-Item Pocketbars.exe | Select-Object Name, Length
} finally { Pop-Location }
