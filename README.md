# Aakam HRMS

From Hiring to Payroll — one workforce platform for Aakam Workforce Solution.

- Requirements: [Aakam HRMS FRD](https://claude.ai/artifact/Mr2QXA9RYG6txbPQt8riUx)
- Build plan: [15-Phase Build Plan](https://claude.ai/artifact/H3LKbWmeRq51m1gmYBDNYj)

## Structure

| Folder | What it is | Tech |
| --- | --- | --- |
| `web/` | The app for browser, phone (installable PWA) and desktop | React, TypeScript, Vite, Tailwind |
| `api/` | Backend REST API, `/api/v1` | ASP.NET Core (.NET 10) |
| `desktop/` | Windows/macOS wrapper around `web/` | Tauri 2 |
| `docs/` | Design notes, ER diagrams, API standards | Markdown |

## Run the web app

```powershell
cd web
npm install
npm run dev
```

Open http://localhost:5173. While the API is not running, `web/.env.development` turns on a
development-only mock sign-in (`VITE_USE_MOCK_API=true`); the demo login is in that file.

## Run the API

Needs the .NET 10 SDK.

```powershell
cd api/src/Aakam.Hrms.Api
dotnet run
```

Health check: http://localhost:5080/api/v1/health. To have the web app use the real API,
set `VITE_USE_MOCK_API=false` in `web/.env.development`.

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
