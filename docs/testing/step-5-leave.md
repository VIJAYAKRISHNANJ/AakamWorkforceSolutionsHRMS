# Step 5 — Leave: manual test checklist

Leave types and balances, apply / approve / cancel, the team calendar, and leave in attendance
(menu: **Leave**, **My Approvals**). Run after `run-tests.cmd` passes. Step 5 is done when staff apply for leave
on their phones and managers approve it.

Tester: ________  Date: ________  Version (commit): ________

## Rules

| Rule | How it works |
| --- | --- |
| Leave year | January to December |
| Standard types | CL 12, SL 12 (half days allowed), EL 15 (full days only), LOP unpaid with no limit |
| New joiners | Get a share of the yearly days for the months left (joined July → 6 of 12) |
| Days counted | Working days only: weekly offs and public holidays in the range are skipped |
| Balance | Days for the year − approved − waiting; paid leave cannot go below zero |
| Approver | The employee's manager; HR when there is no manager; never yourself |
| Cancel | Your own request while waiting, or approved leave that has not started; HR can cancel any |
| Attendance | Approved leave shows as CL / SL / EL (paid) or LOP (unpaid); ½CL for a half day |

## Leave types and balances (HR)

- [ ] Leave → Leave types shows CL, SL, EL and LOP; edit a quota, add a new type, switch one off
- [ ] A duplicate code, or 1.3 days, is refused
- [ ] Leave → Balances shows everyone's available / allocated days; click one to set a different number (* appears)
- [ ] "Back to standard" removes the change

## Apply (staff, on a phone)

- [ ] Apply for leave: the form shows how many working days, and names any holidays skipped
- [ ] Asking for more paid leave than available is refused and suggests Loss of pay
- [ ] Half day is offered only for a single date and only for types that allow it
- [ ] Overlapping an existing request is refused
- [ ] After applying, the balance shows the days as "waiting"; Cancel removes the request

## Approve (manager / HR)

- [ ] The manager gets a notification; My Approvals lists the leave with type, dates, days and reason
- [ ] Approve: the employee is notified; the balance moves from waiting to used
- [ ] Reject needs a reason, which the employee sees under My requests
- [ ] The employee cannot approve their own leave; a colleague who is not the manager cannot either

## Calendar and attendance

- [ ] Leave → Team calendar shows who is on leave this month; colleagues see the dates but not the type
- [ ] My attendance shows the leave days (CL, LOP, ½CL) and the Leave tile counts them
- [ ] The register shows the leave codes and Leave / LOP columns; the Excel export has Paid leave and LOP columns
- [ ] Payable days count paid leave but not LOP

## Audit

- [ ] Audit log shows leave applied, approved, rejected, cancelled, type changes and balance changes

## Real data (done when)

- [ ] Leave types and quotas agreed with the manager
- [ ] At least three staff apply from their phones and their managers approve

Result: ☐ Pass  ☐ Fail — notes: ______________________________
