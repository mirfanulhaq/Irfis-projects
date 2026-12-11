# Uploads this project to GitHub (https://github.com/mirfanulhaq/Irfis-projects), where it lives in
# the ParentalControl/ folder. Commit your changes first. The local repository is not modified:
# a temporary copy's history is rewritten into ParentalControl/ (always giving the same result,
# so each upload simply adds the new commits) and pushed.
param([string] $Remote = 'https://github.com/mirfanulhaq/Irfis-projects.git')
$ErrorActionPreference = 'Stop'
$git = 'C:\Program Files\Git\cmd\git.exe'
$bash = 'C:\Program Files\Git\bin\bash.exe'
$root = Split-Path $PSScriptRoot -Parent
$work = Join-Path $env:TEMP 'shortguard-publish'

if (Test-Path $work) { Remove-Item $work -Recurse -Force }
& $git clone -q $root $work
if ($LASTEXITCODE -ne 0) { throw 'Could not copy the repository.' }

$filter = @'
export FILTER_BRANCH_SQUELCH_WARNING=1
git filter-branch -f --index-filter '
  git ls-files -s | sed "s#\t\"*#&ParentalControl/#" |
    GIT_INDEX_FILE=$GIT_INDEX_FILE.new git update-index --index-info &&
  mv "$GIT_INDEX_FILE.new" "$GIT_INDEX_FILE"
' HEAD
'@
$script = Join-Path $env:TEMP 'shortguard-subdir.sh'
[IO.File]::WriteAllText($script, $filter.Replace("`r`n", "`n"))
Push-Location $work
try {
    & $bash $script.Replace('\', '/')
    if ($LASTEXITCODE -ne 0) { throw 'Rewriting into ParentalControl/ failed.' }
    & $git push $Remote HEAD:main
    if ($LASTEXITCODE -ne 0) { throw 'Upload failed (sign-in needed? run this script in a normal PowerShell window).' }
}
finally {
    Pop-Location
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item $script -ErrorAction SilentlyContinue
}
Write-Output 'Uploaded to GitHub.'
