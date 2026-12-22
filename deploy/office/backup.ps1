# Aakam HRMS - database backup.
# Runs every night from the Windows task "Aakam HRMS backup" (set up by setup.cmd), or now with backup.cmd.
#  - Saves the whole database to C:\AakamHRMS\backups\aakam-hrms-YYYYMMDD-HHMM.dump (pg_dump custom format)
#  - Checks the file can be read back, keeps the newest 14, and deletes older ones
#  - If C:\AakamHRMS\backup-copy-to.txt names a folder (a USB drive, another disk or a synced cloud folder),
#    copies each backup there too and keeps 14 there as well
#  - Writes C:\AakamHRMS\backup-status.json, which administrators see on the dashboard
# Works with the Windows PowerShell 5.1 that comes with Windows.

param(
    [string]$InstallDir = 'C:\AakamHRMS',
    [int]$Keep = 14,
    [string]$Reason = 'nightly'
)

$ErrorActionPreference = 'Stop'
$ConfigFile = Join-Path $InstallDir 'app\appsettings.Local.json'
$BackupDir  = Join-Path $InstallDir 'backups'
$StatusFile = Join-Path $InstallDir 'backup-status.json'
$CopyToFile = Join-Path $InstallDir 'backup-copy-to.txt'
$LogFile    = Join-Path $BackupDir 'backup.log'

function Log([string]$text) {
    $line = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss', [Globalization.CultureInfo]::InvariantCulture) + '  ' + $text
    Write-Host $line
    Add-Content -Path $LogFile -Value $line -Encoding UTF8
}

function Write-Status([bool]$ok, [string]$file, [double]$sizeMb, [string]$message) {
    [ordered]@{
        lastRunUtc = (Get-Date).ToUniversalTime().ToString('o')
        ok         = $ok
        file       = $file
        sizeMb     = [math]::Round($sizeMb, 2)
        message    = $message
        reason     = $Reason
    } | ConvertTo-Json | Set-Content -Path $StatusFile -Encoding UTF8
}

function Remove-Old([string]$folder) {
    Get-ChildItem -Path $folder -Filter 'aakam-hrms-*.dump' -ErrorAction SilentlyContinue |
        Sort-Object Name -Descending | Select-Object -Skip $Keep |
        ForEach-Object { Remove-Item $_.FullName -Force; Log "Removed old backup $($_.Name)" }
}

New-Item -ItemType Directory -Force -Path $BackupDir | Out-Null
try {
    if (-not (Test-Path $ConfigFile)) { throw "Settings file not found: $ConfigFile" }
    $cs = (Get-Content $ConfigFile -Raw | ConvertFrom-Json).ConnectionStrings.Default
    $parts = @{}
    foreach ($kv in $cs.Split(';')) { if ($kv -match '^\s*([^=]+)=(.*)$') { $parts[$Matches[1].Trim().ToLower()] = $Matches[2] } }
    $dbHost = if ($parts['host']) { $parts['host'] } else { 'localhost' }
    $dbPort = if ($parts['port']) { $parts['port'] } else { '5432' }

    $bin = Get-ChildItem 'C:\Program Files\PostgreSQL\*\bin\pg_dump.exe' -ErrorAction SilentlyContinue |
           Sort-Object FullName -Descending | Select-Object -First 1
    if (-not $bin) { throw 'pg_dump.exe was not found under C:\Program Files\PostgreSQL.' }
    $pgRestore = Join-Path $bin.DirectoryName 'pg_restore.exe'

    $name = 'aakam-hrms-{0:yyyyMMdd-HHmm}.dump' -f (Get-Date)
    $target = Join-Path $BackupDir $name
    $env:PGPASSWORD = $parts['password']
    Log "Starting $Reason backup of $($parts['database'])"
    # PowerShell 5.1 turns any stderr line of a program into an error; let the exit code decide instead
    $ErrorActionPreference = 'Continue'
    & $bin.FullName -h $dbHost -p $dbPort -U $parts['username'] -d $parts['database'] -Fc -Z 6 -f $target 2>&1 | ForEach-Object { Log "pg_dump: $_" }
    $dumpExit = $LASTEXITCODE
    # Make sure the backup can be read: list its contents without restoring
    $listing = & $pgRestore --list $target 2>&1
    $listExit = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    if ($dumpExit -ne 0) { throw "pg_dump failed (exit code $dumpExit)." }
    $tables = ($listing | Select-String 'TABLE DATA').Count
    if ($listExit -ne 0 -or $tables -lt 5) { throw "The new backup could not be read back ($tables tables found)." }

    $sizeMb = (Get-Item $target).Length / 1MB
    Log ("Backup OK: {0} ({1:N2} MB, {2} tables)" -f $name, $sizeMb, $tables)
    Remove-Old $BackupDir

    $message = "Backup OK ($tables tables)."
    if (Test-Path $CopyToFile) {
        $copyTo = (Get-Content $CopyToFile -Raw).Trim()
        if ($copyTo) {
            try {
                New-Item -ItemType Directory -Force -Path $copyTo | Out-Null
                Copy-Item $target $copyTo -Force
                Remove-Old $copyTo
                Log "Copied to $copyTo"
                $message += " Copied to $copyTo."
            } catch {
                Log "Could not copy to ${copyTo}: $($_.Exception.Message)"
                $message += " Copy to $copyTo FAILED: $($_.Exception.Message)"
            }
        }
    }
    Write-Status $true $name $sizeMb $message
    exit 0
}
catch {
    Log "BACKUP FAILED: $($_.Exception.Message)"
    Write-Status $false $null 0 "Backup failed: $($_.Exception.Message)"
    exit 1
}
finally {
    Remove-Item Env:\PGPASSWORD -ErrorAction SilentlyContinue
}
