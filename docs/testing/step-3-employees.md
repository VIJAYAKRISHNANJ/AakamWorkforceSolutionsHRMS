# Step 3 — Employees: manual test checklist

Employee records, documents, directory, sign-in accounts and Excel import (menu: **Employees**, **My profile**).
Run after `run-tests.cmd` passes. Step 3 is done when all 15 staff are in the system and each can see
their own profile on a phone.

Tester: ________  Date: ________  Version (commit): ________

## Who sees what

| Role | Directory | Full records (bank, PAN, documents) | Add / edit / import |
| --- | --- | --- | --- |
| Super / Company Administrator, HR Administrator | Yes | Yes | Yes |
| Payroll Administrator | Yes | Yes (read only) | No |
| Everyone else | Yes (current staff only) | Only their own, under My profile | Only their own contact details |

## Add and edit

- [ ] Add employee with only first name and date of joining: code EMP0001 is given; the next one gets EMP0002
- [ ] PAN, IFSC typed in small letters are saved in capitals; phone "98765 43210" is saved as 9876543210
- [ ] A wrong IFSC (SBIN1001234), PAN, UAN (not 12 digits) or phone is refused with a clear message
- [ ] The same code or work email twice is refused
- [ ] Making A report to B and then B report to A is refused ("loop")
- [ ] Bank account number and PAN show as ••••1234 until the eye button is pressed

## Sign-in accounts

- [ ] On an employee with a work email: Create sign-in shows a temporary password once (and emails it if ticked)
- [ ] That person signs in, must change the password, then sees **My profile** with their own details
- [ ] Link existing user lists only users not yet linked; Unlink removes the link but keeps the user
- [ ] Setting Status to "Left the company" needs a last working day, and their sign-in stops working

## Self service (signed in as an employee)

- [ ] Employees shows the directory (cards); clicking a colleague does not open their record
- [ ] My profile: Edit my details changes phone, addresses, blood group and emergency contact
- [ ] Job, bank and PAN cannot be changed there
- [ ] On a phone: the bottom bar has My profile; the page fits the screen

## Documents

- [ ] HR uploads a PDF and a photo; both show with category, size and who uploaded
- [ ] View opens a preview (image inline, PDF in a frame or new tab); Download saves the file
- [ ] A .docx or a renamed text file is refused; a file over 5 MB is refused
- [ ] The employee can upload to their own record but cannot delete; HR can delete
- [ ] On a phone, Upload offers the camera

## Excel import

- [ ] Download template: has an Employees sheet and an Allowed values sheet with your departments
- [ ] Fill 2–3 rows with a mistake (bad date, unknown department): Check file lists each problem by row; nothing is imported
- [ ] Fix the file: Check shows all rows Ready; Import adds them; manager codes from the same file are linked
- [ ] Importing the same file again reports the codes/emails as already existing

## Audit

- [ ] Audit log shows employee.create/update/import, account and document actions; bank and PAN values appear masked

## Real data (done when)

- [ ] All 15 staff imported or added, with department, designation and manager
- [ ] Every staff member has a sign-in and has opened My profile on their phone

Result: ☐ Pass  ☐ Fail — notes: ______________________________
