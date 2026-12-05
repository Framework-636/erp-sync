# M2: Change detection and bridge service

**Goal:** a service that logs exactly which rows were added, changed, or deleted each cycle, with passing tests.
**Finished:** December 5, 2026

## What I did

1. Switched to one branch and one pull request per issue, with squash merging only and `main` protected (#22).
2. Put the ERP behind an interface, `IErpReader`, with a SQL Server reader for the stand-in ERP (#10).
3. Moved the list of tables and columns to read into `appsettings.json` (#11).
4. Turned each row into a fingerprint, a SHA-256 hash of its contents (#12).
5. Compared last cycle's fingerprints with this cycle's to find inserts, updates and deletes (#16).
6. Saved fingerprints in a local SQLite file so they survive a restart (#14).
7. Joined it all up in a background loop that runs every 15 seconds and survives a failed cycle (#18).
8. Wrote 18 unit tests covering fingerprinting, change detection and the store (#20).

## How the bridge works now

```
every 15 seconds, for each table in appsettings.json:
  read rows (IErpReader)  ->  fingerprint each row  ->  load last cycle's fingerprints (SQLite)
  ->  compare  ->  log inserts / updates / deletes  ->  save the new fingerprints
```

## The files, and what each one is for

### `.github/pull_request_template.md`

Pre-fills every pull request description: what it does, `Closes #N`, and how I checked it. `Closes #10` closes issue #10 when the pull request merges. It has to be `#10` with no space. `# 10` is just text, which I found out on four pull requests (see Problems).

### `src/ErpSync.Bridge/Reading/`

- **`IErpReader.cs`**: the one thing the bridge knows about an ERP: "give me this table's rows." Everything else depends on this interface, never on SQL Server, so a reader for a real ERP can be swapped in by changing one line in `Program.cs`.
- **`SqlServerErpReader.cs`**: the stand-in ERP's reader. Builds `SELECT [col], ... FROM [dbo].[Table]` from the settings. Table and column names can't be SQL parameters, so each one is bracketed and any `]` is doubled.
- **`TableDefinition.cs`**: one table's schema, name, key columns and other columns. .NET fills it straight from `appsettings.json`.
- **`ErpRow.cs`**: one row. `Key` is the key values joined with `|` (`HDW-10042|MAIN`), so every row has a single text ID, even with a two-column key.

### `src/ErpSync.Bridge/Fingerprinting/RowFingerprinter.cs`

Turns a row into a 64-character hash. The same contents always give the same hash, and changing even one digit gives a completely different one.

- Columns are sorted by name first, so read order can't change the result.
- Each piece has its length in front (`4:Item`), so `"AB" + "C"` and `"A" + "BC"` can't collide.
- `null` is written as `~`, so a missing value and an empty string differ.
- `InvariantCulture` writes numbers the same way on every PC (`12.5`, never `12,5`).

### `src/ErpSync.Bridge/Detection/`

- **`ChangeDetector.cs`**: compares two "key to fingerprint" lists. A key only in the new list is an insert, a key in both with a different fingerprint is an update, and a key only in the old list is a delete. It uses no database, files or clock, which makes it easy to test.
- **`RowChange.cs`**: one result: the kind, the key, and the new fingerprint (`null` for a delete).

### `src/ErpSync.Bridge/State/`

- **`IFingerprintStore.cs`**: load and save fingerprints. Another interface, so the bridge doesn't care that it's SQLite.
- **`SqliteFingerprintStore.cs`**: SQLite is a whole database in one file, with no server. One table, `Fingerprint` (table name, row key, fingerprint). Saves use an upsert (insert, or overwrite if it exists) inside one transaction, so a crash halfway saves nothing and the next cycle just finds the same changes again.

### `src/ErpSync.Bridge/BridgeOptions.cs` and `appsettings.json`

The `"Bridge"` section holds the tables, `IntervalSeconds` (15) and `StatePath` (`bridge-state.db`). `Program.cs` checks it at startup (`ValidateOnStart`), so a typo stops the bridge with a clear message instead of failing later.

### `src/ErpSync.Bridge/Program.cs`

Registers `SqlServerErpReader` as `IErpReader` and `SqliteFingerprintStore` as `IFingerprintStore`. This is dependency injection: classes ask for an interface in their constructor, and .NET hands them whatever was registered here.

### `src/ErpSync.Bridge/Worker.cs`

The main loop.

- `PeriodicTimer` ticks every 15 seconds measured start to start, so a slow cycle doesn't push later ones back.
- A `try/catch` around each cycle logs failures and tries again next tick, so a database blip no longer stops the service.
- Fingerprints are saved last, only after everything else worked. In M3 the push to the API goes just before the save, so a row is only "remembered" once the cloud has it.
- It logs counts and the first 5 changes per table, so the first run (every row is an insert) doesn't flood the screen.

### `tests/ErpSync.Bridge.Tests/`

18 xUnit tests: 6 for fingerprints (same in, same out; any change, different out), 8 for the detector (insert, update, delete, no change, empty before, empty after, both empty, mixed), and 4 for the store (empty, survives a restart, update and delete, tables kept apart). The store tests use throwaway files in the temp folder.

## Proof it works

Bridge and simulator side by side: the item the simulator added (`HDW-15265`) showed up as an insert, and its sales and receipts showed up as ItemWarehouse updates. Each table takes about 100 ms to check.

Restart test: I stopped the bridge for about 30 seconds while the simulator kept going. The first cycle after restarting found 1 insert, 2 updates and 1 delete on Item, and 54 updates on ItemWarehouse. That's what changed while it was off, not 15,000 inserts. A deleted item (`ELC-13884`) also showed up as deletes of its stock rows, because of `ON DELETE CASCADE` from M1.

## Problems I hit

- **Folder in the wrong place.** I made `.github` inside the simulator project, because VS Code creates a new folder inside whatever is selected. `Move-Item` fixed it. Since then I create folders with `New-Item` from the repo root.
- **Merged with a merge commit, not a squash.** It was harmless, and making squash the only option in the repo settings stopped it happening again.
- **"Pre-login handshake" error.** I started the bridge seconds after `docker compose up -d`. SQL Server accepts connections a moment before it's ready, so I now wait for `Recovery is complete` in `docker logs erp-sync-sql`.
- **"The remote computer refused the network connection."** SQL Server wasn't running at all (a new day, so Docker wasn't started).
- **Issues didn't close.** I wrote `Closes # 10` with a space, so GitHub didn't link the issue. I closed four by hand with a comment linking each pull request. When typed correctly, GitHub shows a pop-up with the issue title.
- **`LF will be replaced by CRLF` warnings.** These are line-ending differences between files made on Linux and Windows. They're harmless.
- **Typing `PS G:\...>` with a command.** PowerShell treats `PS` as `Get-Process`. Only type the command after the `>`.

## What I learned

- Hashing rows avoids needing a reliable "last updated" time from the ERP, which this one (like many legacy ERPs) doesn't have.
- Keep the decision logic (`ChangeDetector`) free of databases and clocks, and it's trivial to test.
- Save state last. If anything before it fails, the work is simply redone next cycle.
- (add your own)
