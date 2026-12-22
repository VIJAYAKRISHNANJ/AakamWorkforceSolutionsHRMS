AAKAM HRMS - OFFICE PC INSTALL
==============================

This folder installs Aakam HRMS on one office PC ("the server"). Staff then use it from their
own PCs and phones on the office network or Wi-Fi.

THE SERVER PC NEEDS
  - Windows 10 or 11, switched on during working hours (set Sleep to "Never" when plugged in)
  - PostgreSQL installed: https://www.postgresql.org/download/windows/
    (remember the "postgres" password you choose during that install)
  - A fixed address on the office network (ask whoever manages the router to reserve this PC's IP),
    so the staff address never changes
  - The office network set to "Private" (Settings > Network & internet > your network)

INSTALL (first time)
  1. Copy this whole AakamHRMS folder to the server PC.
  2. Double-click setup.cmd and click Yes when Windows asks for administrator rights.
  3. Enter the PostgreSQL "postgres" password, then the administrator's email and name.
  4. When it finishes it shows the address for staff, for example  http://192.168.1.20:8080
  5. The first administrator's starting password is in C:\AakamHRMS\FIRST-LOGIN.txt.
     Sign in, choose your own password, then delete that file.
  6. Add staff accounts under Users & Roles. Each person gets a temporary password to change.

UPDATE (new version)
  Copy the new AakamHRMS folder to the server PC and run setup.cmd again.
  The program is replaced; settings, accounts and data are kept.

HOW STAFF OPEN IT
  - PC: open the address in Chrome or Edge, then make a desktop shortcut
    (Edge: ... > Apps > Install this site as an app;  Chrome: ... > Cast, save and share > Create shortcut,
    tick "Open as window"). It then opens like a normal program.
  - Phone: connect to the office Wi-Fi, open the address, then browser menu > Add to Home screen.

TURN ON EMAIL (password reset links, welcome emails, security notices)
  Until this is done, emails are only written to the log and staff cannot reset forgotten
  passwords themselves (an administrator can still reset them in Users & Roles).
  1. Use a company Gmail account. In its Google Account: Security > 2-Step Verification (turn on),
     then Security > App passwords > create one named "Aakam HRMS". Copy the 16-letter password.
  2. On the server PC, open C:\AakamHRMS\app\appsettings.Local.json in Notepad (as administrator)
     and fill in the "Email" part:
        "Mode": "Smtp",
        "Username": "the Gmail address",
        "Password": "the 16-letter app password",
        "FromAddress": "the same Gmail address"
  3. Restart the service: open Command Prompt as administrator and run
        net stop AakamHRMS && net start AakamHRMS
  4. Test: on the sign-in page click "Forgot password?" and enter your own email.
  If staff use a different address than the one setup printed, also change "App" > "PublicUrl".

GOOD TO KNOW
  - It runs as the Windows service "Aakam HRMS" and starts by itself when the PC boots.
  - Errors are logged in Event Viewer > Windows Logs > Application, source "AakamHRMS".
  - The database is backed up every night at 21:00 to C:\AakamHRMS\backups (newest 14 kept).
    Keep a second copy off this PC: put a folder path (USB disk or synced cloud folder) in
    C:\AakamHRMS\backup-copy-to.txt. Back up now: backup.cmd. Restore: restore.cmd.
    Details, and the monthly routine for HR and payroll, are in ADMIN-GUIDE.md.
  - The address uses plain http, which is fine inside the office. Moving to a cloud server later adds https.
  - uninstall.cmd removes the service and firewall rule but keeps C:\AakamHRMS and the database.
