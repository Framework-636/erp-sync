# M3: API and push

**Goal:** a change in the stand-in ERP appears in the cloud copy within 30 seconds, running locally.
**Finished:** December 9, 2026

## What I did

1. Replaced the API template with a `/health` address (#26).
2. Designed the cloud tables, `Item` and `ItemWarehouse`, each with `Revision`, `DeletedAt` and `SyncedAt` (#28).
3. Created the cloud database from code with EF Core migrations: `dotnet ef database update` is the one command (#30).
4. Added `POST /api/ingest`, which takes one table's batch of inserts, updates and deletes (#32).
5. Made ingest safe to retry: a change is saved only if its revision is newer than the stored one (#36).
6. Signed every request from the bridge with HMAC-SHA512 and rejected unsigned, tampered or old requests (#34).
7. Made the bridge push its changes in signed batches, saving fingerprints only after the API accepts them (#38).
8. Recorded every sync run per table (counts, duration, errors), including runs that failed while the API was down (#40).
9. Measured the end-to-end time with a script (#42).

## How it works now

```
Bridge, every 15 seconds, for each table:
  read -> fingerprint -> compare with last cycle            (M2)
  get a revision number (never goes down)                   (#38)
  batches of 500, signed with HMAC-SHA512                   (#34, #38)
      -> POST /api/ingest
             signature + timestamp checked, else 401        (#34)
             each row saved only if revision is newer       (#36)
             deletes set DeletedAt instead of removing      (#28)
      <- 200 OK
  only then: save fingerprints                              (M2)
  queue a run report -> POST /api/sync-runs                 (#40)
```

## The files, and what each one is for

### API (`src/ErpSync.Api/`)

- **`Program.cs`**: reads the `Cloud` connection string and `Signing:Secret` (refuses to start without them), registers the database, the ingesters and the run recorder, and maps `/health`, `/api/ingest` and `/api/sync-runs`.
- **`Data/Item.cs`, `Data/ItemWarehouse.cs`**: the cloud tables. Only the columns the bridge reads, with the same sizes as the ERP, so nothing gets cut off or rounded. No foreign key between them, so rows can arrive in any order.
- **`Data/ISyncedRow.cs`**: the three sync columns every table shares. It lets the ingest code apply the revision rule once for both tables.
- **`Data/SyncRun.cs`**: one table's run in one cycle. `Id` is a plain increasing number for the key; the bridge's `RunId` GUID has a unique index instead, because random GUIDs as the key would fragment the table.
- **`Data/CloudDbContext.cs`**: EF Core's view of the database, one `DbSet` per table.
- **`Data/Migrations/`**: `CreateCloudTables` and `AddSyncRuns`. EF writes these from the classes; each holds only the difference from the last one.
- **`Ingest/TableIngester.cs`**: the shared ingest loop. It looks up existing rows in chunks of 500 (SQL Server allows about 2,100 parameters per query), skips any change that isn't newer, inserts or updates the rest, soft-deletes, and saves the whole batch in one transaction.
- **`Ingest/ItemIngester.cs`, `Ingest/ItemWarehouseIngester.cs`**: what's specific to each table: its key and its columns.
- **`Ingest/RowValues.cs`, `Ingest/IngestBatch.cs`, `Ingest/IngestException.cs`**: reading typed values out of the JSON, the request shapes, and "this batch is malformed" (a 400, so the bridge knows resending won't help).
- **`Security/SignatureVerificationMiddleware.cs`**: runs before every `/api` request. Rejects missing signatures, timestamps more than 5 minutes off, and signatures that don't match. `/health` stays open.
- **`Runs/SyncRunRecorder.cs`**: saves run reports, skipping any `RunId` it already has.

### Shared (`src/ErpSync.Shared/RequestSigner.cs`)

HMAC-SHA512 over `timestamp + "\n" + body`, compared with `FixedTimeEquals` so the check takes the same time whether the first or last byte is wrong. The bridge and the API use this one file, so they can't sign differently.

### Bridge (`src/ErpSync.Bridge/`)

- **`Pushing/BatchBuilder.cs`**: turns changes into batches of 500 and splits `A100|MAIN` back into named key columns.
- **`Pushing/IngestClient.cs`**: serializes once, signs those exact bytes, sends, and throws on anything but success. Uses a named `HttpClient` from `IHttpClientFactory` with the standard resilience handler, which retries quick failures a few times.
- **`Pushing/PushBatch.cs`, `Pushing/SyncRunReport.cs`**: the JSON shapes sent to the API.
- **`State/SqliteFingerprintStore.cs`**: now also hands out revision numbers: the bigger of "last + 1" and "now in milliseconds". It always goes up, and a fresh `bridge-state.db` still starts above anything the API already has.
- **`State/SqliteRunQueue.cs`**: run reports wait here until the API confirms them, so failures during an outage still arrive afterwards.
- **`Worker.cs`**: each table now syncs in its own try/catch and returns a report, so one failing table doesn't stop the others.

### Scripts

- **`scripts/sample-batch.ps1`**: posts a hand-made, signed batch. `-Unsigned` and `-Tamper` show the API rejecting both.
- **`scripts/measure-latency.ps1`**: changes a random quantity in the ERP and times how long it takes to reach the cloud.

### Tests

Bridge and API tests run without SQL Server: the API tests use EF Core's in-memory database and a fake `HttpContext`, and the bridge tests use temp SQLite files and a fake API. They cover ingest, the revision rule, signing, the middleware, batching, revisions, the run queue and run recording. M3 added 30 tests, for 48 in total.

## Proof it works

- **First full sync:** after deleting `bridge-state.db`, about 5,000 items and 10,400 stock rows reached `ErpSyncCloud` in the first cycle.
- **API down, then back:** with the API stopped, the bridge logged failures and kept the changes. When it came back, the next cycle delivered everything it had missed (64 updates and 6 deletes on ItemWarehouse), and the failed run reports arrived with their errors.
- **Attacks:** an unsigned request and a tampered one both got 401.
- **Under 30 seconds:** `measure-latency.ps1 -Runs 10`: 10 of 10 changes arrived. Fastest 0.7 s, average 9.3 s, slowest 14.7 s. That fits the 15-second cycle: a change waits for the next cycle, then takes well under a second to reach the cloud.

## Problems I hit

- **Pasted the API's `Program.cs` into the simulator's.** The paths look alike in VS Code. `git restore` fixed it, and I now check the full path before pasting.
- **Saved a secret with the placeholder `YOUR-PASSWORD`.** The connection failed later. I re-ran `user-secrets set` with the real password.
- **Old code still running.** `/health` stayed `Healthy` with SQL stopped because I hadn't restarted the API after changing `Program.cs`. `dotnet run` doesn't reload code.
- **"File is locked by ErpSync.Api".** The build can't replace files a running program is using. I stop the API, bridge and simulator before building.
- **Settings missing.** The bridge refused to start without `ApiBaseUrl` in `appsettings.json`. That's the startup validation doing its job.
- **Similar file names.** I put `SyncRunRecorder.cs` (API) where `SyncRunReport.cs` (bridge) belonged.
- **A long line cut off when copying,** which gave "Expected expression" errors at the end of a line.
- **Packages I didn't add.** While I was fixing a build error, `Microsoft.Bcl.Cryptography` and `System.Text.Json` 11.x appeared in three `.csproj` files. Both are built into .NET 10, so I restored the files. Lesson: check `git status` for files I didn't mean to change.
- **NuGet now defaults to 11.x packages.** .NET 11 is out, and this repo is on .NET 10, so every `dotnet add package` gets `--version 10.0.x`.
- **PR titles.** Two squash commits on `main` have the wrong title because I merged before editing the PR title.

## What I learned

- Saving fingerprints only after the API says OK turns "retry" into almost nothing: the next cycle just finds the same changes again.
- Revision numbers plus soft deletes make resends and late arrivals harmless: old data can't overwrite new data, or bring a deleted row back.
- HMAC proves who sent a request and that nobody changed it; the timestamp stops old requests being replayed.
- The failures you most want to record happen exactly when you can't send them, so queue first and send later.
