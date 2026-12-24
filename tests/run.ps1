# Builds the app with its tests and runs all parts at the same time against pretend routers.
# Needs Python with the "cryptography" package. Pictures of every page end up in tests\out.
param([string]$Python = 'python')
$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$out = "$PSScriptRoot\out"
New-Item -ItemType Directory -Force $out | Out-Null
Push-Location (Split-Path $PSScriptRoot)
$procs = @()
try {
    & "$fw\csc.exe" /nologo /target:exe /optimize+ /warn:4 /codepage:65001 /main:Pocketbars.Tests "/out:$out\Pocketbars.exe" "/lib:$fw,$fw\WPF" `
        /win32icon:assets\app.ico /resource:src\Theme.xaml,Theme.xaml `
        /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll /r:System.Xaml.dll /r:UIAutomationTypes.dll `
        /r:System.Security.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll src\*.cs tests\Tests.cs
    if ($LASTEXITCODE) { throw 'Build failed' }
    $parts = 'api', 'light', 'dark', 'clicks'
    $ports = 18081..18084
    $procs += $ports | ForEach-Object { Start-Process $Python "`"$PSScriptRoot\mock_router.py`" $_" -PassThru -WindowStyle Hidden }
    foreach ($port in $ports) {
        foreach ($try in 1..80) { try { (New-Object Net.Sockets.TcpClient '127.0.0.1', $port).Close(); break } catch { Start-Sleep -Milliseconds 100 } }
    }
    $runs = foreach ($i in 0..3) {
        $env:POCKETBARS_DATA = "$out\data-$($parts[$i])"
        Remove-Item "$env:POCKETBARS_DATA\settings.txt", "$env:POCKETBARS_DATA\history.txt" -ErrorAction SilentlyContinue
        $p = Start-Process "$out\Pocketbars.exe" "$($parts[$i]) $($ports[$i]) `"$out`"" -PassThru -NoNewWindow -RedirectStandardOutput "$out\$($parts[$i]).txt"
        $null = $p.Handle # keeps ExitCode readable
        $p
    }
    $procs += $runs
    $until = (Get-Date).AddSeconds(90)
    foreach ($p in $runs) { $null = $p.WaitForExit([Math]::Max(0, [int]($until - (Get-Date)).TotalMilliseconds)) }
    Get-Content ($parts | ForEach-Object { "$out\$_.txt" })
    if ($runs | Where-Object { -not $_.HasExited }) { throw 'Tests did not finish in time' }
    if ($runs | Where-Object { $_.ExitCode }) { throw 'Tests failed' }
} finally {
    $procs | Where-Object { -not $_.HasExited } | Stop-Process
    Pop-Location
}
