// The shapes the API's /api/dashboard endpoints send back (see DashboardModels.cs in the API).
// TypeScript checks every use of these at build time, so a typo like `row.rowcount` fails `npm run build`.
// Dates arrive as ISO text ("2026-12-11T02:13:13+00:00"); JSON has no date type.

export interface TableStatus {
  table: string;
  rowCount: number;
  deletedCount: number;
  lastSuccessAt: string | null;
  secondsBehind: number | null;
  lastRunAt: string | null;
  lastError: string | null;
}

export interface RecentChange {
  table: string;
  key: string;
  summary: string;
  deleted: boolean;
  revision: number;
  syncedAt: string;
}

export interface FailedRun {
  runId: string;
  table: string;
  startedAt: string;
  durationMs: number;
  error: string;
  receivedAt: string;
}
