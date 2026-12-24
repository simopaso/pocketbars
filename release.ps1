# Publishes the version in src\App.cs as a GitHub release. Needs the GitHub CLI, and everything pushed to main.
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Push-Location $PSScriptRoot
try {
    git fetch -q origin main
    if ((git status --porcelain) -or (git rev-parse HEAD) -ne (git rev-parse origin/main)) { throw 'Commit and push to main first.' }
    $version = [regex]::Match((Get-Content src\App.cs -Raw), 'AssemblyVersion\("(\d+\.\d+\.\d+)').Groups[1].Value
    .\build.ps1 | Out-Null
    $hash = (Get-FileHash Pocketbars.exe -Algorithm SHA256).Hash
    gh release create "v$version" Pocketbars.exe --target (git rev-parse HEAD) --title "Version $version" --generate-notes --notes "SHA-256 of Pocketbars.exe: ``$hash``"
} finally { Pop-Location }
