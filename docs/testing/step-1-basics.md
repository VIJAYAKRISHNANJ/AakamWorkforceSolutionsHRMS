# Step 1 — Basics: manual test checklist

Forgot password, email, notifications. Run after `run-tests.cmd` passes.
With `Email:Mode` = `Log` (default), emails appear in the API window instead of a mailbox.

Tester: ________  Date: ________  Version (commit): ________

## Forgot password

- [ ] Login page shows "Forgot password?" next to Password
- [ ] Entering any email shows "Check your email" (same message for unknown emails)
- [ ] The email (API window, or inbox once SMTP is on) has a "Choose a new password" link
- [ ] The link opens "Choose a new password"; the rule checklist turns green while typing
- [ ] Saving shows "Password changed"; signing in with the new password works
- [ ] Opening the same link again says it is invalid or has expired
- [ ] A locked account can sign in again after a reset

## Users & Roles email options

- [ ] Add user with "Email the sign-in details" ticked: the dialog says it was emailed; the email has the temporary password and a sign-in link
- [ ] Reset password asks first, with an option to email the new temporary password

## Notifications

- [ ] A new user sees "Welcome to Aakam HRMS" under the bell
- [ ] After changing password, "Your password was changed" appears and a notice email is sent
- [ ] Locking an account (5 wrong passwords) alerts administrators: "Account locked: <name>"
- [ ] Clicking a notification marks it read and opens its page; the badge count drops
- [ ] "Mark all read" clears the badge; Notifications page shows All / Unread
- [ ] On a phone the bell panel fits the screen

## Real email (once Gmail SMTP is configured)

- [ ] Forgot password email arrives in the inbox within a minute (check spam the first time)
- [ ] Links in emails open the office address, not localhost

Result: ☐ Pass  ☐ Fail — notes: ______________________________
