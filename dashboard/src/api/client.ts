import type { FailedRun, RecentChange, TableStatus } from "./types";

// Every call goes to /api/... on the page's own address. While developing, Vite's proxy
// (vite.config.ts) passes it on to the API at localhost:5147.

// One helper for all three endpoints: fetch, fail loudly on a non-2xx answer, read the JSON.
// <T> is a "type parameter": the caller says what shape the JSON is, e.g. getJson<TableStatus[]>(...).
async function getJson<T>(path: string, signal: AbortSignal): Promise<T> {
  const response = await fetch(path, { signal });
  if (!response.ok) {
    throw new Error(`${path} answered ${response.status} ${response.statusText}`);
  }
  return (await response.json()) as T;
}

export function getTableStatus(signal: AbortSignal) {
  return getJson<TableStatus[]>("/api/dashboard/tables", signal);
}

export function getRecentChanges(signal: AbortSignal, take = 50) {
  return getJson<RecentChange[]>(`/api/dashboard/changes?take=${take}`, signal);
}

export function getFailures(signal: AbortSignal, take = 20) {
  return getJson<FailedRun[]>(`/api/dashboard/failures?take=${take}`, signal);
}
