# Aakam HRMS — Administrator guide

For the person who looks after Aakam HRMS in the office. It covers the monthly routine, common tasks,
backups and what to do when something goes wrong. Installing and updating the program is in
**README-OFFICE.txt**.

## 1. What it is

- One office PC (the **server**) runs Aakam HRMS. Staff open it in a browser on their PC or phone while on the
  office network: the address looks like `http://192.168.1.20:8080`.
- It starts by itself when the server PC starts. The server PC must be on during working hours and at backup
  time (21:00 by default).
- Everything is in one database on the server PC. It is backed up every night (section 5).

## 2. Who can do what

| Role | Can |
| --- | --- |
| Super Administrator | Everything, including roles and permissions |
| Company Administrator | Users, company setup, employees, attendance, leave, payroll, reports, audit log |
| HR Administrator | Company setup, employees, attendance, leave (not salaries or payroll) |
| Payroll Administrator | Salaries, payroll and payslips; reads employees, attendance and leave |
| Manager | Their team: approves leave and attendance corrections, sees who is in today |
| Employee | Own profile, check in / out, leave, corrections, payslips |

A person's manager is set on their employee record ("Reports to"). Without one, HR approves their requests.
Roles are changed under **Users & Roles**; what each role may do is under **Users & Roles → Roles**.

## 3. Monthly routine

| When | Who | What |
| --- | --- | --- |
| Every day | Staff | Check in on arrival and check out when leaving (Dashboard → Check in) |
| Every day | Managers | Decide requests under **My Approvals** |
| Month end + 1–2 days | HR | Attendance → Register: look for **MP** (missed check-out) and **A** (absent) and get them corrected or confirmed |
| Then | HR | Make sure no corrections or leave for that month are still waiting (My Approvals) |
| Then | HR | Attendance → Register → **Lock month** |
| Then | Payroll | Payroll → Payroll runs → **Start payroll** for that month |
| Then | Payroll | Check each payslip; add bonuses / deductions / TDS with **Adjust**; download the **Salary register** |
| Then | Payroll | **Finalize**. Staff are notified and can download payslips under **My payslips** |
| Then | Payroll | Pay salaries from the bank using the Salary register (the system does not send money) |

Once a month's payroll is finalized it cannot be changed, and that month's attendance stays locked. A mistake is
fixed in the next month with **Adjust** (additional earnings or other deductions) and a note.

## 4. Common tasks

**Someone joins**
1. Employees → **Add employee** (or Import from Excel for several). Give a work email.
2. On their record: **Create sign-in**. Give them the temporary password privately (or tick "email" once email is set up).
3. Payroll → Salaries: set their salary from their joining month.
4. Their leave for the first year is worked out automatically for the months left.

**Someone leaves**
1. Edit their employee record: Status **Left the company** and the last working day. Their sign-in stops working.
2. Include them in that month's payroll as usual (they are paid for the days up to their last day).

**Someone forgot their password**
- They use **Forgot password?** on the sign-in page (needs email set up), or an administrator uses
  **Users & Roles → reset password** and gives them the temporary password.
- After 5 wrong passwords an account is locked for 15 minutes; an administrator can unlock it at once.

**New year**
- Enter next year's holidays (Organization → Holidays) in December.
- Leave balances start fresh on 1 January. To carry days forward, set that person's days under
  **Leave → Balances** for the new year.

**Salary revision**
- Payroll → Salaries → edit → choose the month it applies from. Earlier months keep the old salary.

**Rules**
- Shift times, grace time, half day and weekly offs: Attendance → **Shift rules**.
- PF, ESI and professional tax: Payroll → **PF, ESI & PT** (check your state's professional tax slabs).
- Leave types and yearly days: Leave → **Leave types**.

## 5. Backups

- Every night at 21:00 the task **Aakam HRMS backup** saves the database to `C:\AakamHRMS\backups`
  and keeps the newest 14. If the PC was off at 21:00, it runs when the PC next starts.
- The **Dashboard** shows administrators the last backup. "Needs attention" means it failed or is more than two
  days old: open `C:\AakamHRMS\backups\backup.log` to see why.
- **Keep a copy away from the server PC** (if the PC breaks or is stolen, backups on it are lost too):
  put a folder path in `C:\AakamHRMS\backup-copy-to.txt`, for example `E:\HRMS-Backups` (a USB disk) or a
  synced company OneDrive/Google Drive folder. Each backup is copied there as well.
- Backups contain salaries and personal data. Keep the copy somewhere only administrators can open.
- **Take a backup now**: double-click `C:\AakamHRMS\backup.cmd`.

**Restore** (only if data was lost or badly changed)
1. Double-click `C:\AakamHRMS\restore.cmd` and choose the backup (newest is 1).
2. Type `RESTORE` to confirm. A safety backup of the current data is taken first, then everything is replaced
   by the chosen backup. Anything entered after that backup was taken is lost.
3. To restore a copy from the other drive: `restore.cmd -File "E:\HRMS-Backups\aakam-hrms-20260101-2100.dump"`

Test a restore once on a spare PC (install Aakam HRMS there, copy a backup over, run restore.cmd), so you know it
works before you need it.

## 6. When something goes wrong

| Problem | Check |
| --- | --- |
| Nobody can open the address | Is the server PC on and awake? On it, open `http://localhost:8080`. If that fails: Services → **Aakam HRMS** → Start |
| Works on the server but not on other PCs / phones | Are they on the office network? Is the server's network set to **Private**? Did the server's IP address change? (Ask for a fixed IP on the router) |
| "Cannot reach the server" on a phone | Phone on office Wi-Fi, not mobile data |
| Error messages | Event Viewer → Windows Logs → Application, source **AakamHRMS** |
| Emails not arriving | README-OFFICE.txt → "Turn on email"; check the spam folder |
| Backup "Needs attention" | `C:\AakamHRMS\backups\backup.log`; is the task **Aakam HRMS backup** enabled in Task Scheduler? |
| Someone sees too much or too little | Users & Roles: their roles; Roles: what each role may do |

Every change (who did what, when) is recorded under **Users & Roles → Audit log**.

## 7. Updating

Get the new AakamHRMS folder from the developer, copy it to the server PC and run `setup.cmd` again. The program
is replaced; data, settings and backups are kept. Take a backup (`backup.cmd`) just before updating.
