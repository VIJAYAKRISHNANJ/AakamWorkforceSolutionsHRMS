# Aakam HRMS - restore the database from a backup.  Run through restore.cmd (it asks for administrator rights).
# Replaces ALL current data with the chosen backup. Before restoring it takes a safety backup of the current data,
# so a wrong choice can be undone by restoring that one.
# Works with the Windows PowerShell 5.1 that comes with Windows.

param(
    [string]$InstallDir = 'C:\AakamHRMS',
    [string]$File = '',
    # Skip the 'Type RESTORE' question (for scripted use only)
    [switch]$Yes
)

$ErrorActionPreference = 'Stop'
$ServiceName = 'AakamHRMS'
$ConfigFile  = Join-Path $InstallDir 'app\appsettings.Local.json'
$BackupDir   = Join-Path $InstallDir 'backups'

function Fail($text) { Write-Host ''; Write-Host "ERROR: $text" -ForegroundColor Red; exit 1 }

if (-not (Test-Path $ConfigFile)) { Fail "Aakam HRMS is not installed here ($ConfigFile not found)." }

# ---------------------------------------------------------------- choose the backup
if (-not $File) {
    $list = @(Get-ChildItem -Path $BackupDir -Filter 'aakam-hrms-*.dump' -ErrorAction SilentlyContinue | Sort-Object Name -Descending)
    if ($list.Count -eq 0) { Fail "No backups found in $BackupDir. To restore a copy from elsewhere, run: restore.cmd -File <path>" }
    Write-Host 'Backups (newest first):'
    for ($i = 0; $i -lt $list.Count; $i++) {
        Write-Host ('  {0,2}. {1}   {2:dd MMM yyyy HH:mm}   {3:N1} MB' -f ($i + 1), $list[$i].Name, $list[$i].LastWriteTime, ($list[$i].Length / 1MB))
    }
    $pick = Read-Host 'Number of the backup to restore [1 = newest]'
    if (-not $pick) { $pick = '1' }
    $n = 0
    if (-not [int]::TryParse($pick, [ref]$n) -or $n -lt 1 -or $n -gt $list.Count) { Fail 'That is not one of the numbers above.' }
    $File = $list[$n - 1].FullName
}
if (-not (Test-Path $File)) { Fail "Backup file not found: $File" }

Write-Host ''
Write-Host "This replaces ALL data in Aakam HRMS with the backup $([IO.Path]::GetFileName($File))." -ForegroundColor Yellow
Write-Host 'Anything entered after that backup was taken will be lost (a safety backup of the current data is taken first).' -ForegroundColor Yellow
if (-not $Yes -and (Read-Host 'Type RESTORE to continue') -cne 'RESTORE') { Write-Host 'Nothing was changed.'; exit 0 }

# ---------------------------------------------------------------- safety backup of the current data
Write-Host ''
Write-Host '== Taking a safety backup of the current data' -ForegroundColor Cyan
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'backup.ps1') -InstallDir $InstallDir -Reason 'before-restore' -Keep 30
if ($LASTEXITCODE -ne 0) { Fail 'The safety backup failed, so nothing was restored. See backups\backup.log.' }

# ---------------------------------------------------------------- restore
$cs = (Get-Content $ConfigFile -Raw | ConvertFrom-Json).ConnectionStrings.Default
$parts = @{}
foreach ($kv in $cs.Split(';')) { if ($kv -match '^\s*([^=]+)=(.*)$') { $parts[$Matches[1].Trim().ToLower()] = $Matches[2] } }
$dbHost = if ($parts['host']) { $parts['host'] } else { 'localhost' }
$dbPort = if ($parts['port']) { $parts['port'] } else { '5432' }
$bin = Get-ChildItem 'C:\Program Files\PostgreSQL\*\bin\pg_restore.exe' -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1
if (-not $bin) { Fail 'pg_restore.exe was not found under C:\Program Files\PostgreSQL.' }

$service = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
if ($service -and $service.Status -ne 'Stopped') {
    Write-Host '== Stopping Aakam HRMS' -ForegroundColor Cyan
    Stop-Service -Name $ServiceName -Force
    (Get-Service $ServiceName).WaitForStatus('Stopped', [TimeSpan]::FromSeconds(30))
}

Write-Host '== Restoring' -ForegroundColor Cyan
$env:PGPASSWORD = $parts['password']
$ErrorActionPreference = 'Continue' # pg_restore notices go to stderr; the exit code decides
& $bin.FullName -h $dbHost -p $dbPort -U $parts['username'] -d $parts['database'] --clean --if-exists --no-owner --single-transaction --exit-on-error $File 2>&1 |
    ForEach-Object { Write-Host "  $_" }
$restoreExit = $LASTEXITCODE
$ErrorActionPreference = 'Stop'
Remove-Item Env:\PGPASSWORD -ErrorAction SilentlyContinue

if ($service) {
    Write-Host '== Starting Aakam HRMS' -ForegroundColor Cyan
    Start-Service -Name $ServiceName
}
if ($restoreExit -ne 0) {
    Fail "The restore failed (exit code $restoreExit). It ran as one transaction, so the data was left as it was."
}
Write-Host ''
Write-Host 'Restore finished. Sign in and check the data.' -ForegroundColor Green
