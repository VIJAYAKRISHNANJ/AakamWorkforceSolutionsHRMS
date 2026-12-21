# Step 0 — Foundation: manual test checklist

Run before each demo or office update. Use test accounts with made-up names, never real staff data.
Automated tests (`run-tests.cmd`) already cover the API rules; this list checks what people see.

Tester: ________  Date: ________  Version (commit): ________

## Sign-in (laptop browser)

- [ ] Login page shows the Aakam blue-violet design
- [ ] Wrong password shows "Invalid username or password."
- [ ] Correct password signs in and shows the dashboard
- [ ] A new user signing in with a temporary password is sent to "Set your own password"
- [ ] On that page the rule checklist turns green as the password meets each rule
- [ ] Reusing an old password is refused with a clear message
- [ ] 5 wrong passwords lock the account; the message says how long
- [ ] Sign out returns to the login page; the browser Back button does not show private pages

## Users & Roles (as administrator)

- [ ] Add user: the temporary password appears once with a Copy button
- [ ] Search and the role / status filters narrow the list
- [ ] Edit user: change roles, untick Active; that person is signed out
- [ ] Locked user shows "Locked"; Unlock lets them sign in again
- [ ] Reset password gives a new temporary password
- [ ] Roles tab: Super Administrator is marked Fixed; ticking a permission and saving works
- [ ] Audit log lists the actions above with the admin's email; Show details opens
- [ ] Sign-in history shows the failed and successful attempts

## Permissions

- [ ] An Employee does not see "Users & Roles" in the menu
- [ ] An HR Administrator sees Users but has no Add / Edit buttons

## Phone (office Wi-Fi)

- [ ] Login and dashboard fit the screen; bottom tabs work
- [ ] Users & Roles shows cards instead of a table
- [ ] Add to Home screen creates an Aakam HRMS icon that opens the app

## Office install (after `setup.cmd`)

- [ ] Another PC on the office network opens `http://<server-ip>:8080`
- [ ] After restarting the server PC, the address works again without anyone signing in to Windows

Result: ☐ Pass  ☐ Fail — notes: ______________________________
