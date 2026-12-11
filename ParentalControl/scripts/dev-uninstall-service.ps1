# DEVELOPMENT ONLY: removes the test installation of the ShortGuard service and its test data.
# Must run as administrator.
param([Parameter(Mandatory)] [string] $LogFile)
$ErrorActionPreference = 'Stop'
Start-Transcript -Path $LogFile -Force | Out-Null
try {
    if (Get-Service ShortGuard -ErrorAction SilentlyContinue) {
        Stop-Service ShortGuard -Force -ErrorAction SilentlyContinue
        sc.exe delete ShortGuard | Out-Null
        Write-Output "Service removed."
    } else {
        Write-Output "Service was not installed."
    }
    Get-Process ShortGuard.Monitor -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep 1
    $install = Join-Path $env:ProgramFiles 'ShortGuard'
    if (Test-Path $install) {
        Remove-Item $install -Recurse -Force
        Write-Output "Program files removed: $install"
    }
    $data = Join-Path $env:ProgramData 'ShortGuard'
    if (Test-Path $data) {
        Remove-Item $data -Recurse -Force
        Write-Output "Test data removed: $data"
    }
    Write-Output "UNINSTALL OK"
}
catch {
    Write-Output "UNINSTALL FAILED: $_"
}
finally {
    Stop-Transcript | Out-Null
}
