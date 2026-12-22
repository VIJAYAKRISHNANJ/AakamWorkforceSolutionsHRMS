# Step 4 — Attendance: manual test checklist

Check-in / check-out, shift rules, corrections and the monthly register (menu: **Attendance**, **My Approvals**;
the Dashboard has the Check in button). Run after `run-tests.cmd` passes. Step 4 is done when one full week of real
attendance is recorded and exported.

Tester: ________  Date: ________  Version (commit): ________

## Rules (Attendance → Shift rules, HR)

| Rule | Default |
| --- | --- |
| Shift | 09:30 – 18:30 |
| Late | check-in after shift start + 15 min grace, on working days |
| Present | 8 h or more worked |
| Half day | 4 h to under 8 h |
| Absent | under 4 h, or no check-in on a past working day |
| Missed check-out (MP) | checked in on a past day but never checked out |
| Weekly off | Sunday; optional Saturdays by week (e.g. 2nd and 4th) |
| Holidays | Public holidays from Organization → Holidays |

- [ ] Change the shift and the 2nd/4th Saturday rule, save, reload: the values stay
- [ ] An end time before the start, or a half day longer than a full day, is refused

## Check in and out (staff, phone and laptop)

- [ ] Dashboard shows "Today" with a Check in button and the shift times
- [ ] Check in: In time appears; status "Checked in"; "Late" if after shift start + grace
- [ ] Checking in twice is refused; Check out shows Out time and hours worked; "Check out again" moves the Out time
- [ ] With "Share my location" ticked, the phone asks for permission; refusing it still records the punch
- [ ] Someone without an employee record sees no Today card on the Dashboard

## My attendance

- [ ] The month calendar shows P / HD / A / MP / H / WO and • for late; totals above it match
- [ ] Arrows move between months; future days are blank
- [ ] Tap a past day → Request correction → enter times and a reason → it shows "pending" on that day
- [ ] A second request for the same day is refused; a pending request can be cancelled

## Approvals (manager, or HR when the employee has no manager)

- [ ] The manager gets a notification and sees the request in My Approvals with recorded vs asked times
- [ ] Approve: the day changes in the employee's calendar and is marked as corrected
- [ ] Reject needs a reason; the employee sees it under My correction requests
- [ ] Nobody can approve their own request; a colleague who is not the manager cannot approve
- [ ] Team today lists direct reports with In / Out / Late

## Register, export and lock (HR)

- [ ] Register shows everyone employed that month with codes and totals (P, HD, A, Late, Payable, Hours)
- [ ] Clicking a day lets HR set its times (both empty clears it)
- [ ] Export to Excel downloads attendance-YYYY-MM.xlsx with colours, totals and a legend
- [ ] Lock month is refused for the current month and while corrections are pending
- [ ] After locking a past month: no punches, corrections or edits for it; Unlock allows them again

## Audit

- [ ] Audit log shows check-in/out, correction request/approve/reject, record edits, export and lock/unlock

## Real data (done when)

- [ ] Every staff member checks in and out for one full week
- [ ] Missed punches from that week are corrected and approved
- [ ] The week's register is exported and checked by the manager

Result: ☐ Pass  ☐ Fail — notes: ______________________________
