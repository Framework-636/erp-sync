# M4: Dashboard

**Goal:** one page shows per-table status, recent changes, and failures.
**Finished:** December 10, 2026

## What I did

1. Created the dashboard as a Vite + React + TypeScript project in `dashboard/` (#46).
2. Added three read-only API endpoints for it under `/api/dashboard` (#48).
3. Built the per-table status view: row counts, last sync time, seconds behind, and an In sync / Behind / Failing badge (#50).
4. Built the recent changes list, where rows that just arrived flash (#52).
5. Built the failures view, which shows when a failure was only reported after an outage (#54).

## How it works now

```
Browser (localhost:5173)      Vite dev server              API (localhost:5147)            SQL Server
  React page, every 5 s  -->   proxies /api/*   -->   GET /api/dashboard/tables     -->   ErpSyncCloud
                                                      GET /api/dashboard/changes          Item, ItemWarehouse,
                                                      GET /api/dashboard/failures         SyncRun
                                                      (no signature: read-only)
```

The bridge keeps writing through the signed `/api/ingest` and `/api/sync-runs` from M3. The dashboard only reads.

## The files, and what each one is for

### API (`src/ErpSync.Api/`)

- **`Dashboard/DashboardModels.cs`**: the three JSON shapes the dashboard gets (`TableStatus`, `RecentChange`, `FailedRun`). They're kept separate from the EF tables, so adding a column to `Item` doesn't change the API's answers by accident.
- **`Dashboard/DashboardQueries.cs`**: the database questions. Counts run as `COUNT(*)` in SQL Server. "Seconds behind" is now minus the end of the last successful run. Recent changes take the newest rows from each table and merge them. `take` is capped at 200.
- **`Program.cs`**: maps the three GETs with `MapGroup("/api/dashboard")`, and the signature check now skips that path. The browser can't hold the signing secret, and only GETs are mapped there, so nothing unsigned can change data (a POST gets 405).

### Dashboard (`dashboard/`)

- **`vite.config.ts`**: dev server on port 5173 (`strictPort`, so it never quietly moves), plus a proxy that sends `/api` to the API. The browser sees one site, so no CORS is needed while developing.
- **`src/api/types.ts`**: TypeScript versions of the API's JSON shapes. A misspelled field fails the build instead of showing a blank cell.
- **`src/api/client.ts`**: one function per endpoint, all going through `getJson`, which throws on any non-2xx answer.
- **`src/hooks/usePolling.ts`**: calls an endpoint now, then again 5 seconds after each call finishes, so a slow API never gets a pile-up. If a call fails, it keeps the last good data and reports the error. When the component goes away, it cancels the request in flight (`AbortController`) and clears the timer.
- **`src/format.ts`**: number, time, date and duration formatting in the viewer's own locale and time zone.
- **`src/components/TableStatusView.tsx`**: the status table and badges. Behind means more than 60 seconds, which is four missed 15-second cycles.
- **`src/components/RecentChangesView.tsx`**: the 25 newest rows. It compares each answer with the previous one to find the rows that just arrived, and those flash.
- **`src/components/FailuresView.tsx`**: the 20 newest failed runs, with the full error. It marks reports that reached the API more than a minute after the run started.
- **`src/App.tsx`, `src/App.css`, `src/index.css`**: the page layout and plain CSS. Colours are CSS variables, with a dark set that follows the Windows setting.

### Tests

`tests/ErpSync.Api.Tests/DashboardTests.cs` covers row counts, seconds behind from the last good run, a table with no runs yet, merging changes from both tables, failures only, and the `take` cap. They use a fixed clock so the times come out the same on every run. M4 added 5 tests, for 54 in total. The dashboard itself is checked by TypeScript and `oxlint` on every `npm run build` and `npm run lint`.

## Proof it works

- **Live numbers:** the endpoints returned about 5,000 items and 10,400 stock rows from `ErpSyncCloud`, about 11 seconds behind.
- **Live page:** with the API, bridge and simulator running, the status card stays In sync, new warehouse changes appear and flash about every 15 seconds, and the M3 outage run shows under Failures.
- **Failure states:** stopping the bridge turns both tables Behind within a minute. Stopping the API shows a "Can't reach the API" banner while keeping the last numbers on screen, and the page recovers by itself when the API comes back.
- **Signing still on:** an unsigned `POST /api/ingest` still gets 401.

## Problems I hit

- **`npm` in the wrong folder.** `npm run build` failed with `ENOENT ... package.json` from the repo root. The npm commands run inside `dashboard/`, and the `dotnet` commands run from the repo root.
- **My editor reformats TypeScript.** VS Code saved the Vite files with double quotes and semicolons. That's harmless, but new files should match so diffs only show real changes.
- **LF/CRLF warnings on `git add`.** These came from files created on Linux. Git converts the line endings on Windows, so there's nothing to fix.
- **Columns hidden by the browser side panel.** The page looked broken until I widened the window.
- **A lint rule I didn't expect.** Reading a React ref while drawing the page is flagged (`react(refs)`), so the flash for new rows keeps the previous answer in state instead.

## What I learned

- The browser can't keep a secret. Anything the page uses is readable by whoever opens it, so the dashboard gets its own read-only endpoints instead of the bridge's signed ones. Real sign-in comes in M6.
- A dev proxy avoids CORS while developing. In M5, when the dashboard and API live at different addresses, the API will need a CORS rule.
- Polling with "wait after each call" is simpler than websockets and is enough for a 15-second sync.
- Keeping the last good data on screen with an error banner is friendlier than blanking the page when the API blips.
- TypeScript types that mirror the C# records catch mismatches at build time, before anyone opens the page.
