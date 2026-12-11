# Builds the ShortGuard installer: runs the tests, publishes the three programs with
# everything they need (no separate .NET install required), then compiles the Inno Setup script.
# Result: artifacts\installer\ShortGuard-Setup-<version>.exe
param([switch] $SkipTests)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$publish = Join-Path $root 'artifacts\publish'

[xml] $props = Get-Content (Join-Path $root 'Directory.Build.props')
$version = $props.Project.PropertyGroup.Version
Write-Output "Building ShortGuard $version"

if (-not $SkipTests) {
    dotnet test (Join-Path $root 'tests\ShortGuard.Core.Tests') -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed - installer not built.' }
}

if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
foreach ($project in 'ShortGuard.Service', 'ShortGuard.Monitor', 'ShortGuard.Dashboard') {
    dotnet publish (Join-Path $root "src\$project") -c Release -r win-x64 --self-contained true -o $publish --nologo
    if ($LASTEXITCODE -ne 0) { throw "Publishing $project failed." }
}
Get-ChildItem $publish -Filter *.pdb -Recurse | Remove-Item

$iscc = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 is not installed.' }

& $iscc /Q "/DAppVersion=$version" "/DPublishDir=$publish" (Join-Path $root 'installer\ShortGuard.iss')
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup failed.' }
Get-ChildItem (Join-Path $root 'artifacts\installer') | Select-Object Name, @{n='MB';e={[math]::Round($_.Length/1MB,1)}}
