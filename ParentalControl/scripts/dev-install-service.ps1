# DEVELOPMENT ONLY: installs ShortGuard from a local build folder so it can be tested.
# The real installer (Step 7) replaces this. Must run as administrator.
param(
    [Parameter(Mandatory)] [string] $SourceDir,     # published app files
    [Parameter(Mandatory)] [string] $LogFile,
    [string] $DevToolExe,                           # optional: configure test users
    [string] $ConfigureArgs                         # comma-separated, e.g. "monitor,Test,TikTok=0"
)
$ErrorActionPreference = 'Stop'
$InstallDir = Join-Path $env:ProgramFiles 'ShortGuard'
Start-Transcript -Path $LogFile -Force | Out-Null
try {
    if (Get-Service ShortGuard -ErrorAction SilentlyContinue) {
        Write-Output "Removing previous test installation..."
        Stop-Service ShortGuard -Force -ErrorAction SilentlyContinue
        sc.exe delete ShortGuard | Out-Null
        Start-Sleep 2
    }
    Get-Process ShortGuard.Monitor -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep 1

    Write-Output "Copying files to $InstallDir"
    if (Test-Path $InstallDir) { Remove-Item $InstallDir -Recurse -Force }
    New-Item -ItemType Directory $InstallDir | Out-Null
    Copy-Item (Join-Path $SourceDir '*') $InstallDir -Recurse -Force

    New-Service -Name ShortGuard `
        -BinaryPathName "`"$(Join-Path $InstallDir 'ShortGuard.Service.exe')`"" `
        -DisplayName 'ShortGuard Parental Control' `
        -Description 'Limits time spent on YouTube Shorts, Instagram Reels, TikTok and Dailymotion videos.' `
        -StartupType Automatic | Out-Null

    # If the service ever crashes, Windows restarts it after 5 seconds.
    sc.exe failure ShortGuard reset= 86400 actions= restart/5000/restart/5000/restart/5000 | Out-Null

    Start-Service ShortGuard
    Start-Sleep 3
    Get-Service ShortGuard | Format-List Name, Status, StartType

    if ($DevToolExe) {
        Write-Output "Configuring test users: $ConfigureArgs"
        & $DevToolExe @($ConfigureArgs -split ',')
    }
    Write-Output "INSTALL OK"
}
catch {
    Write-Output "INSTALL FAILED: $_"
}
finally {
    Stop-Transcript | Out-Null
}
