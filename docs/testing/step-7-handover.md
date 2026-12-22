# Step 7 — Dashboard, reports, handover: checklist

Run after `run-tests.cmd` passes. Step 7 is done when the system runs on the office PC and the manager has the
admin guide ([deploy/office/ADMIN-GUIDE.md](../../deploy/office/ADMIN-GUIDE.md)).

Tester: ________  Date: ________  Version (commit): ________

## Dashboard

- [ ] Staff: Today card with Check in, "My requests", "On leave today", "Next holidays", and Go to shortcuts
- [ ] Managers: "Waiting for you" appears when a request from their team is waiting, and opens My Approvals
- [ ] HR: Attendance today (checked in / expected, not yet, late, on leave) and Headcount by department
- [ ] Payroll: last payroll net pay and status; a warning when someone has no salary
- [ ] Administrators: Backup card (OK with time and size, or what is wrong)
- [ ] Menu shows only what is built (no Clients, Candidates, Performance … placeholders)

## Reports (Reports menu)

- [ ] Employee list Excel: all current staff; "include people who left" adds them; phone numbers keep leading zeros
- [ ] Attendance register for a chosen month
- [ ] Leave balances for a chosen year (allowed / used / waiting / left per type)
- [ ] Salary register for a chosen payroll month
- [ ] An employee without HR rights has no Reports menu and gets "not allowed" if they open the address

## Office PC install

- [ ] `deploy\office\build-office.cmd` builds `dist-office\AakamHRMS` with ADMIN-GUIDE.md, backup.cmd and restore.cmd
- [ ] On the office PC: PostgreSQL installed, `setup.cmd` run, staff address printed
- [ ] First backup taken during setup; Task Scheduler shows **Aakam HRMS backup** daily at 21:00
- [ ] `C:\AakamHRMS\backup-copy-to.txt` points to a USB disk or synced folder; the next backup appears there too
- [ ] Restore tested once on a spare PC (or after a fresh backup) with `restore.cmd`
- [ ] Two staff phones and one other PC open the address on the office Wi-Fi
- [ ] Email turned on with the company Gmail (README-OFFICE.txt) and "Forgot password?" tested

## Handover

- [ ] Real data entered: company, departments, designations, holidays, all staff with sign-ins and salaries
- [ ] Manager walked through ADMIN-GUIDE.md: monthly routine, joining / leaving, backups, restore
- [ ] Manager has the Super Administrator sign-in; the developer's own accounts are switched off
- [ ] GitHub repositories set to private

Result: ☐ Pass  ☐ Fail — notes: ______________________________
