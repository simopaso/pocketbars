# Measures processor and memory use against a pretend router. Usage: tests\cost.ps1 [-Python path]
param([string]$Python = 'python')
$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$out = "$PSScriptRoot\out\cost"
New-Item -ItemType Directory -Force $out | Out-Null
Push-Location (Split-Path $PSScriptRoot)
$procs = @()
try {
    & "$fw\csc.exe" /nologo /target:exe /optimize+ /warn:4 /codepage:65001 /main:Pocketbars.Tests "/out:$out\Pocketbars.exe" "/lib:$fw,$fw\WPF" `
        /win32icon:assets\app.ico /resource:src\Theme.xaml,Theme.xaml `
        /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:System.Xaml.dll /r:UIAutomationTypes.dll `
        /r:System.Security.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll src\*.cs tests\Tests.cs
    if ($LASTEXITCODE) { throw 'Build failed' }
    $procs += Start-Process $Python "`"$PSScriptRoot\mock_router.py`" 18090" -PassThru -WindowStyle Hidden
    foreach ($try in 1..80) { try { (New-Object Net.Sockets.TcpClient '127.0.0.1', 18090).Close(); break } catch { Start-Sleep -Milliseconds 100 } }
    $env:POCKETBARS_DATA = "$out\data"
    Remove-Item "$env:POCKETBARS_DATA\settings.txt", "$env:POCKETBARS_DATA\history.txt" -ErrorAction SilentlyContinue
    & "$out\Pocketbars.exe" cost 18090 "$out"
} finally {
    $procs | Where-Object { -not $_.HasExited } | Stop-Process
    Pop-Location
}
