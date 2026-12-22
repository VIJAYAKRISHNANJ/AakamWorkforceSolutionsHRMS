# Aakam HRMS

From Hiring to Payroll — one workforce platform for Aakam Workforce Solution.

- Requirements: [Aakam HRMS FRD](https://claude.ai/artifact/Mr2QXA9RYG6txbPQt8riUx)
- Build plan: [15-Phase Build Plan](https://claude.ai/artifact/H3LKbWmeRq51m1gmYBDNYj)
- What was built first: [MVP plan for a 15-person company](https://claude.ai/artifact/Nv1FZZBzzzBvuvafhpE5P7)

## What is in it (MVP)

| Area | What people can do |
| --- | --- |
| Sign-in and security | Sign in, forgot password, forced first password change, lockout, roles and permissions, audit log, notifications |
| Organization | Company details and logo, departments, designations, holiday calendar |
| Employees | Records with job, statutory and bank details, documents, directory, My profile, Excel import, sign-in accounts |
| Attendance | Check in / out from phone or PC, shift rules, late and half days, corrections approved by the manager, monthly register, month lock |
| Leave | Leave types and yearly balances, apply / approve / cancel, team calendar, leave and LOP in attendance |
| Payroll | Salaries with history, PF / ESI / professional tax, monthly run from locked attendance, payslip PDFs, salary register |
| Dashboard and reports | Today's attendance, headcount, approvals waiting, payroll and backup status; Excel reports |

Manual test checklists for each step are in [docs/testing](docs/testing). The administrator's guide for the office
is [deploy/office/ADMIN-GUIDE.md](deploy/office/ADMIN-GUIDE.md).

## Structure

| Folder | What it is | Tech |
| --- | --- | --- |
| `web/` | The app for browser, phone (installable PWA) and desktop | React, TypeScript, Vite, Tailwind |
| `api/` | Backend REST API, `/api/v1` | ASP.NET Core (.NET 10) |
| `desktop/` | Windows/macOS wrapper around `web/` | Tauri 2 |
| `docs/` | Design notes, ER diagrams, API standards | Markdown |

## Quick start (Command Prompt)

Needs Node.js, the .NET 10 SDK, PostgreSQL running, and the git-ignored
`api\src\Aakam.Hrms.Api\appsettings.Local.json` (database, sign-in key and first admin).

```
cd C:\Users\VIJAY56\OneDrive\Documents\Projects\AakamWorkforceSolutionsHRMS
run-dev.cmd
```

This opens two windows, **Aakam HRMS - API** (http://localhost:5080) and **Aakam HRMS - Web**
(http://localhost:5173), then opens the app in your browser. Close both windows to stop.
You can also double-click `run-dev.cmd` in File Explorer.

## Run each part separately

API (applies database migrations and first-run data on start):

```
cd api
dotnet run --project src\Aakam.Hrms.Api --launch-profile http
```

Web app, in a second window (it forwards `/api` calls to the API on port 5080):

```
cd web
npm install
npm run dev
```

Health check: http://localhost:5080/api/v1/health

## Install in the office (staff use it like normal software)

One office PC runs Aakam HRMS as a Windows service; staff open it from their PCs and phones on the
office network. The API serves the web app too, so there is a single address such as
`http://192.168.1.20:8080`.

1. On your development PC, build the package:

   ```
   deploy\office\build-office.cmd
   ```

   This creates `dist-office\AakamHRMS` (program, web app and install scripts; no .NET needed on the office PC).
2. Copy that folder to the office PC (which needs PostgreSQL installed) and run `setup.cmd` there.
   It asks for administrator rights, the `postgres` password and the first administrator's email,
   then installs to `C:\AakamHRMS`, creates the `aakam_hrms_prod` database, installs and starts the
   **Aakam HRMS** service, opens the firewall port and prints the staff address.
3. To update later, build a new package and run `setup.cmd` again: data and settings are kept.
4. Setup also schedules a nightly database backup (21:00, newest 14 kept in `C:\AakamHRMS\backups`) and installs
   `backup.cmd` and `restore.cmd`. The dashboard shows administrators when the last backup ran.

Full steps for the office, including how staff add it to their desktop or phone home screen, are in
[deploy/office/README-OFFICE.txt](deploy/office/README-OFFICE.txt).

## Run the desktop app (Windows/macOS)

Needs Rust and, on Windows, the Microsoft C++ build tools ("Desktop development with C++").

```powershell
cd desktop
npm install
npm run dev     # opens the app in a desktop window, using the web dev server
npm run build   # makes installers in desktop/src-tauri/target/release/bundle
```

The desktop build loads the web app from inside the installer, so relative `/api` calls won't
reach a server. Before `npm run build`, set `VITE_API_URL` to the deployed API address
(for example in `web/.env.production`).

## Theme

Blue-to-violet brand gradient (`#1f5bff` → `#7b1fe0`), Outfit font, near-white surfaces.
Tokens live in `web/src/index.css`.
