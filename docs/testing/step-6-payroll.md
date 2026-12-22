# Step 6 — Payslips / basic payroll: manual test checklist

Salaries, PF / ESI / professional tax, the monthly run, payslip PDFs and the salary register
(menu: **Payroll** for payroll staff, **My payslips** for everyone). Run after `run-tests.cmd` passes.
Step 6 is done when one month's payslips match the current payroll to the rupee (parallel run).

Tester: ________  Date: ________  Version (commit): ________

## How pay is worked out

| Item | Rule (defaults; change under Payroll → PF, ESI & PT) |
| --- | --- |
| Paid days | From the locked attendance: present, half days, holidays, weekly offs and paid leave. Absent days and LOP are not paid |
| Earned components | Basic, HRA, special and other allowance × paid days ÷ days in the month, to the rupee |
| PF | 12% of earned basic, basic capped at ₹15,000 (or full basic if ticked); employer pays the same 12% |
| ESI | Only if the monthly gross salary is ₹21,000 or less: 0.75% employee, 3.25% employer, rounded up |
| Professional tax | By slab on the earned gross; default Karnataka: ₹200 from ₹25,000 |
| TDS | Monthly amount entered on the salary (or typed for one month on the payslip) |
| Net pay | Gross − PF − ESI − PT − TDS − other deductions |

Who: Super / Company Administrator and Payroll Administrator. HR Administrators do not see salaries.

## Setup

- [ ] Payroll → PF, ESI & PT: check the rates and your state's professional tax slabs with the manager; save
- [ ] Payroll → Salaries: everyone without a salary is flagged; set each salary from a month; monthly and yearly gross shown
- [ ] A raise from a later month keeps the old salary in History

## Monthly run

- [ ] Starting payroll before the month's attendance is locked is refused with a clear message
- [ ] Lock the month (Attendance → Register), then Payroll runs → Start payroll for that month
- [ ] Each payslip shows paid days, LOP, gross, PF, ESI, PT, TDS and net; employees without a salary are listed
- [ ] Adjust: add a bonus and a note, or other deductions, or this month's TDS; the net changes; Recalculate keeps it
- [ ] Deductions bigger than gross are refused
- [ ] Salary register downloads an Excel sheet with totals
- [ ] Before finalizing, staff see no payslip
- [ ] Finalize: staff are notified; the run can no longer be changed, deleted or its attendance unlocked

## Payslips (staff, on a phone)

- [ ] My payslips lists each finalized month with net pay
- [ ] View opens the PDF; Download saves it as payslip-YYYY-MM.pdf
- [ ] The PDF shows company name and address (and logo if uploaded), employee details, masked bank account,
      earnings and deductions, net pay in figures and words
- [ ] A colleague cannot open someone else's payslip; Payroll is not in their menu

## Parallel run (done when)

- [ ] Run last month in the system next to the current payroll (Excel / accountant)
- [ ] Every employee's gross, PF, ESI, PT, TDS and net match to the rupee; differences explained and fixed

Result: ☐ Pass  ☐ Fail — notes: ______________________________
