# Aakam HRMS - office PC install / update.  Run through setup.cmd (it asks for administrator rights).
# First run : copies the program to C:\AakamHRMS, creates the database and settings, installs the
#             Windows service "AakamHRMS", opens the firewall port, starts it, prints the address.
# Later runs: replaces the program with the new version and restarts. Settings and data are kept.
# Works with the Windows PowerShell 5.1 that comes with Windows.

param(
    [int]$Port = 8080,
    # Time of the nightly database backup (24-hour clock); the PC must be on then, or it runs when it next starts
    [string]$BackupTime = '21:00'
)

$ErrorActionPreference = 'Stop'
$ServiceName = 'AakamHRMS'
$InstallDir  = 'C:\AakamHRMS'
$AppDir      = Join-Path $InstallDir 'app'
$ConfigFile  = Join-Path $AppDir 'appsettings.Local.json'
$Source      = Join-Path $PSScriptRoot 'app'
$DbName      = 'aakam_hrms_prod'
$DbUser      = 'aakam_app'

function Step($text) { Write-Host ''; Write-Host "== $text" -ForegroundColor Cyan }
function Fail($text) { Write-Host ''; Write-Host "ERROR: $text" -ForegroundColor Red; exit 1 }

function New-RandomString([int]$length, [string]$chars) {
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $bytes = New-Object byte[] ($length * 2)
    $rng.GetBytes($bytes)
    $out = New-Object System.Text.StringBuilder
    for ($i = 0; $i -lt $length; $i++) {
        $idx = ([int]$bytes[2 * $i] * 256 + [int]$bytes[2 * $i + 1]) % $chars.Length
        [void]$out.Append($chars[$idx])
    }
    $out.ToString()
}

function New-Password {
    # Meets the sign-in password rules: upper, lower, digit, symbol, 14 characters
    $p = (New-RandomString 1 'ABCDEFGHJKLMNPQRSTUVWXYZ') + (New-RandomString 1 'abcdefghijkmnpqrstuvwxyz') +
         (New-RandomString 1 '23456789') + (New-RandomString 1 '!@#$%*?') +
         (New-RandomString 10 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789')
    -join ($p.ToCharArray() | Sort-Object { Get-Random })
}

function Invoke-Psql([string]$psql, [string]$sql, [string]$db = 'postgres') {
    $result = & $psql -h localhost -U postgres -d $db -v ON_ERROR_STOP=1 -tAc $sql 2>&1
    if ($LASTEXITCODE -ne 0) { Fail "PostgreSQL command failed: $result" }
    ($result | Out-String).Trim()
}

if (-not (Test-Path (Join-Path $Source 'Aakam.Hrms.Api.exe'))) {
    Fail "Run this from the AakamHRMS package folder (the 'app' folder with Aakam.Hrms.Api.exe is missing)."
}

$version = if (Test-Path (Join-Path $PSScriptRoot 'VERSION.txt')) { (Get-Content (Join-Path $PSScriptRoot 'VERSION.txt') -Raw).Trim() } else { 'unknown' }
Write-Host "Aakam HRMS office setup  (version $version)" -ForegroundColor Green

$existing = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
$firstInstall = -not (Test-Path $ConfigFile)

# ---------------------------------------------------------------- stop the running version
if ($existing -and $existing.Status -ne 'Stopped') {
    Step 'Stopping the running Aakam HRMS service'
    Stop-Service -Name $ServiceName -Force
    (Get-Service $ServiceName).WaitForStatus('Stopped', [TimeSpan]::FromSeconds(30))
}

# ---------------------------------------------------------------- copy program files
Step "Copying the program to $AppDir"
New-Item -ItemType Directory -Force -Path $AppDir | Out-Null
# /MIR mirrors the new version; settings file is excluded so it is never overwritten or deleted
& robocopy $Source $AppDir /MIR /XF appsettings.Local.json /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { Fail "Copying files failed (robocopy code $LASTEXITCODE)." }
Copy-Item (Join-Path $PSScriptRoot 'VERSION.txt') $InstallDir -Force -ErrorAction SilentlyContinue

# ---------------------------------------------------------------- first install: database + settings
if ($firstInstall) {
    Step 'Setting up the database (first install)'
    $psql = Get-ChildItem 'C:\Program Files\PostgreSQL\*\bin\psql.exe' -ErrorAction SilentlyContinue |
            Sort-Object FullName -Descending | Select-Object -First 1
    if (-not $psql) { Fail 'PostgreSQL is not installed on this PC. Install it (https://www.postgresql.org/download/windows/), then run setup.cmd again.' }
    Write-Host "Using $($psql.FullName)"

    $secure = Read-Host 'Enter the PostgreSQL "postgres" password (chosen when PostgreSQL was installed)' -AsSecureString
    $env:PGPASSWORD = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))

    $dbPassword = New-RandomString 28 'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789'
    $roleExists = Invoke-Psql $psql.FullName "select 1 from pg_roles where rolname = '$DbUser'"
    if ($roleExists -eq '1') {
        Invoke-Psql $psql.FullName "alter role $DbUser with login password '$dbPassword'" | Out-Null
    } else {
        Invoke-Psql $psql.FullName "create role $DbUser login password '$dbPassword'" | Out-Null
    }
    $dbExists = Invoke-Psql $psql.FullName "select 1 from pg_database where datname = '$DbName'"
    if ($dbExists -ne '1') { Invoke-Psql $psql.FullName "create database $DbName owner $DbUser" | Out-Null }
    Remove-Item Env:\PGPASSWORD
    Write-Host "Database '$DbName' ready (login '$DbUser')."

    Step 'First administrator account'
    $adminEmail = ''
    while ($adminEmail -notmatch '^[^@\s]+@[^@\s]+\.[^@\s]+$') { $adminEmail = (Read-Host 'Administrator email (used to sign in)').Trim() }
    $adminName = (Read-Host 'Administrator full name [Administrator]').Trim()
    if (-not $adminName) { $adminName = 'Administrator' }
    $adminPassword = New-Password

    # Address staff use; links in emails (password reset, welcome) start with it
    $primaryIp = Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue |
                 Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*' -and $_.PrefixOrigin -ne 'WellKnown' } |
                 Select-Object -First 1 -ExpandProperty IPAddress
    if (-not $primaryIp) { $primaryIp = 'localhost' }

    $keyBytes = New-Object byte[] 48
    [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($keyBytes)

    $config = [ordered]@{
        Urls              = "http://0.0.0.0:$Port"
        ConnectionStrings = @{ Default = "Host=localhost;Port=5432;Database=$DbName;Username=$DbUser;Password=$dbPassword" }
        Jwt               = @{ SigningKey = [Convert]::ToBase64String($keyBytes) }
        Seed              = [ordered]@{ AdminEmail = $adminEmail; AdminName = $adminName; AdminPassword = $adminPassword }
        Database          = @{ MigrateAndSeedOnStartup = $true }
        Server            = @{ RequireHttps = $false }
        App               = @{ PublicUrl = "http://${primaryIp}:$Port" }
        # Emails are written to the log until Mode is set to "Smtp" with a mail account (see README-OFFICE.txt)
        Email             = [ordered]@{ Mode = 'Log'; Host = 'smtp.gmail.com'; Port = 587; Username = ''; Password = ''; FromAddress = ''; FromName = 'Aakam HRMS' }
    }
    $config | ConvertTo-Json -Depth 5 | Set-Content -Path $ConfigFile -Encoding UTF8

    $loginNote = Join-Path $InstallDir 'FIRST-LOGIN.txt'
    @(
        'Aakam HRMS - first administrator sign-in',
        "Email:             $adminEmail",
        "Starting password: $adminPassword",
        '',
        'You will be asked to choose your own password at first sign-in.',
        'Delete this file after you have signed in.'
    ) | Set-Content -Path $loginNote -Encoding UTF8

    # Only administrators (and the service) may read the secrets
    & icacls $ConfigFile /inheritance:r /grant:r 'Administrators:F' 'SYSTEM:F' 'NT AUTHORITY\LocalService:R' | Out-Null
    & icacls $loginNote /inheritance:r /grant:r 'Administrators:F' 'SYSTEM:F' | Out-Null
}

# The service account needs to read the program folder
& icacls $InstallDir /grant 'NT AUTHORITY\LocalService:(OI)(CI)RX' | Out-Null

# Read the port actually configured (a later run keeps the first install's port)
$cfg = Get-Content $ConfigFile -Raw | ConvertFrom-Json
if ($cfg.Urls -match ':(\d+)$') { $Port = [int]$Matches[1] }

# ---------------------------------------------------------------- Windows service
if (-not $existing) {
    Step 'Installing the Windows service'
    New-Service -Name $ServiceName -DisplayName 'Aakam HRMS' `
        -Description 'Aakam HRMS server: web app and API for office staff.' `
        -BinaryPathName ('"' + (Join-Path $AppDir 'Aakam.Hrms.Api.exe') + '"') -StartupType Automatic | Out-Null
    # Least-privilege built-in account; restart automatically if it ever stops unexpectedly
    # Through cmd: Windows PowerShell 5.1 drops the empty "" that sc.exe needs here
    & cmd.exe /c "sc.exe config $ServiceName obj= `"NT AUTHORITY\LocalService`" password= `"`"" | Out-Null
    & sc.exe failure $ServiceName reset= 86400 actions= restart/5000/restart/10000/restart/30000 | Out-Null
}

# Event Viewer source for the service's error messages (creating it needs administrator rights)
if (-not [System.Diagnostics.EventLog]::SourceExists($ServiceName)) {
    New-EventLog -LogName Application -Source $ServiceName
}

# ---------------------------------------------------------------- firewall
if (-not (Get-NetFirewallRule -DisplayName 'Aakam HRMS' -ErrorAction SilentlyContinue)) {
    Step "Allowing office devices to connect on port $Port"
    New-NetFirewallRule -DisplayName 'Aakam HRMS' -Direction Inbound -Protocol TCP -LocalPort $Port `
        -Action Allow -Profile Domain, Private | Out-Null
}
$publicNets = Get-NetConnectionProfile -ErrorAction SilentlyContinue | Where-Object { $_.NetworkCategory -eq 'Public' }
if ($publicNets) {
    Write-Host "Note: this PC's network '$($publicNets[0].Name)' is set to Public, so other devices are blocked." -ForegroundColor Yellow
    Write-Host '      In Settings > Network & internet, set the office network to Private.' -ForegroundColor Yellow
}

# ---------------------------------------------------------------- nightly backup
Step "Setting up the nightly database backup ($BackupTime)"
foreach ($f in 'backup.ps1', 'restore.ps1', 'backup.cmd', 'restore.cmd') {
    Copy-Item (Join-Path $PSScriptRoot $f) $InstallDir -Force
}
$backupDir = Join-Path $InstallDir 'backups'
New-Item -ItemType Directory -Force -Path $backupDir | Out-Null
# Backups hold salaries and personal data: only administrators and SYSTEM may read them
& icacls $backupDir /inheritance:r /grant:r 'Administrators:(OI)(CI)F' 'SYSTEM:(OI)(CI)F' | Out-Null

$action = New-ScheduledTaskAction -Execute 'powershell.exe' `
    -Argument ('-NoProfile -ExecutionPolicy Bypass -File "' + (Join-Path $InstallDir 'backup.ps1') + '"')
$trigger = New-ScheduledTaskTrigger -Daily -At $BackupTime
# StartWhenAvailable: if the PC was off at backup time, the backup runs as soon as it is back on
$taskSettings = New-ScheduledTaskSettingsSet -StartWhenAvailable -ExecutionTimeLimit (New-TimeSpan -Hours 1)
$principal = New-ScheduledTaskPrincipal -UserId 'SYSTEM' -LogonType ServiceAccount -RunLevel Highest
Register-ScheduledTask -TaskName 'Aakam HRMS backup' -Action $action -Trigger $trigger -Settings $taskSettings `
    -Principal $principal -Description 'Nightly backup of the Aakam HRMS database to C:\AakamHRMS\backups (keeps 14).' -Force | Out-Null
Write-Host "Backups are saved in $backupDir (the newest 14 are kept)."
Write-Host "Tip: to keep a second copy on another drive, put that folder's path in $InstallDir\backup-copy-to.txt"

# ---------------------------------------------------------------- start and check
Step 'Starting Aakam HRMS'
Start-Service -Name $ServiceName
$ok = $false
for ($i = 0; $i -lt 45; $i++) {
    Start-Sleep -Seconds 2
    try {
        $r = Invoke-WebRequest "http://localhost:$Port/api/v1/health" -UseBasicParsing -TimeoutSec 3
        if ($r.StatusCode -eq 200) { $ok = $true; break }
    } catch { }
}
if (-not $ok) {
    Fail "The service did not answer on port $Port. See Event Viewer > Windows Logs > Application (source: AakamHRMS)."
}

# The database now exists with all its tables: take a first backup so the dashboard shows one straight away
Step 'Taking a first backup'
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $InstallDir 'backup.ps1') -Reason 'setup'
if ($LASTEXITCODE -ne 0) { Write-Host "The first backup failed; see $backupDir\backup.log. The nightly task will try again." -ForegroundColor Yellow }

$ips = Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue |
       Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*' -and $_.PrefixOrigin -ne 'WellKnown' } |
       Select-Object -ExpandProperty IPAddress

Write-Host ''
Write-Host 'Aakam HRMS is running.' -ForegroundColor Green
Write-Host 'Staff open this address in a browser on the office network:'
foreach ($ip in $ips) { Write-Host "    http://${ip}:$Port" -ForegroundColor White }
Write-Host "On this PC: http://localhost:$Port"
if ($firstInstall) {
    Write-Host ''
    Write-Host "First administrator sign-in details are in $InstallDir\FIRST-LOGIN.txt" -ForegroundColor Yellow
}
