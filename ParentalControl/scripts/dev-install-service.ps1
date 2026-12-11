# DEVELOPMENT ONLY: installs the ShortGuard service from a local build folder so it can be tested.
# The real installer (Step 7) replaces this. Must run as administrator.
param(
    [Parameter(Mandatory)] [string] $ServiceExe,
    [Parameter(Mandatory)] [string] $LogFile
)
$ErrorActionPreference = 'Stop'
Start-Transcript -Path $LogFile -Force | Out-Null
try {
    if (Get-Service ShortGuard -ErrorAction SilentlyContinue) {
        Write-Output "Removing previous test installation..."
        Stop-Service ShortGuard -Force -ErrorAction SilentlyContinue
        sc.exe delete ShortGuard | Out-Null
        Start-Sleep 2
    }

    New-Service -Name ShortGuard `
        -BinaryPathName "`"$ServiceExe`"" `
        -DisplayName 'ShortGuard Parental Control' `
        -Description 'Limits time spent on YouTube Shorts, Instagram Reels, TikTok and Dailymotion videos.' `
        -StartupType Automatic | Out-Null

    # If the service ever crashes, Windows restarts it after 5 seconds.
    sc.exe failure ShortGuard reset= 86400 actions= restart/5000/restart/5000/restart/5000 | Out-Null

    Start-Service ShortGuard
    Start-Sleep 3
    Get-Service ShortGuard | Format-List Name, DisplayName, Status, StartType
    Write-Output "INSTALL OK"
}
catch {
    Write-Output "INSTALL FAILED: $_"
}
finally {
    Stop-Transcript | Out-Null
}
