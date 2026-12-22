# Step 2 — Company setup: manual test checklist

Company details, departments, designations and the holiday calendar (menu: **Organization**).
Run after `run-tests.cmd` passes. Step 2 is done when the company's real departments,
designations and this year's holidays are entered.

Tester: ________  Date: ________  Version (commit): ________

## Who sees what

| Role | Holidays, departments, designations | Company details | Can change |
| --- | --- | --- | --- |
| Super / Company Administrator | Yes | Yes | Yes |
| HR Administrator | Yes | Yes | Yes |
| Payroll Administrator | Yes | Yes (read only) | No |
| Everyone else | Yes | No tab | No |

- [ ] Signed in as an Employee: Organization shows Holidays, Departments, Designations; no Add or Edit buttons; no Company details tab
- [ ] Signed in as a Payroll Administrator: Company details shows but fields cannot be edited

## Company details

- [ ] Legal name starts as the company name; saving shows "Saved" and "Last updated …"
- [ ] PAN, TAN and GSTIN typed in small letters are saved in capitals
- [ ] A wrong PAN (e.g. ABCD1234F) shows an error explaining the format
- [ ] A GSTIN that does not contain the PAN is refused
- [ ] A PIN code starting with 0 is refused
- [ ] Upload a PNG/JPEG logo under 300 KB: it shows in the box; Remove clears it
- [ ] A logo over 300 KB, or an SVG, is refused with a message

## Departments and designations

- [ ] Add a department with a code in small letters: the code shows in capitals
- [ ] Adding a second department with the same code, or the same name in different case, is refused
- [ ] Edit a department, untick Active: it disappears; "Show inactive" brings it back greyed out
- [ ] Same checks for designations (no code)

## Holidays

- [ ] Add this year's holidays (Public and Optional); the list is in date order with weekday shown
- [ ] The count above the list ("N public · M optional") is right
- [ ] Adding a second holiday on the same date is refused and names the existing one
- [ ] Arrows switch years; each year shows only its own holidays
- [ ] Past holidays are greyed out
- [ ] Delete asks first, then removes the holiday
- [ ] On a phone the list and dialogs fit the screen

## Audit

- [ ] Users & Roles → Audit log shows company.update, department.create/update, designation.*, holiday.* with who did it

## Real data entered (done when)

- [ ] Company details and logo
- [ ] All real departments
- [ ] All real designations
- [ ] This year's holiday list, checked by the manager

Result: ☐ Pass  ☐ Fail — notes: ______________________________
