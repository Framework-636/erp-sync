import { useState } from "react";
import { getRecentChanges } from "../api/client";
import type { RecentChange } from "../api/types";
import { formatTime } from "../format";
import { usePolling } from "../hooks/usePolling";

const SHOW = 25;

// One id per version of a row: the same row changed again gets a new revision, so a new id.
function changeId(change: RecentChange): string {
  return `${change.table}|${change.key}|${change.revision}`;
}

// The API client takes (signal, take). usePolling only passes the signal, so we wrap it.
function loadChanges(signal: AbortSignal) {
  return getRecentChanges(signal, SHOW);
}

/** Recent changes (#52): the newest rows the API wrote, refreshed every 5 s. New arrivals flash briefly. */
export function RecentChangesView() {
  const { data, error, updatedAt } = usePolling(loadChanges, 5000);

  // Which rows arrived in the latest refresh, so they can flash. We compare each new answer with
  // the one before it. React's recommended way: keep the previous answer in state, and when
  // `data` changes, update both during this render (no extra effect or timer needed).
  const [previous, setPrevious] = useState(data);
  const [newIds, setNewIds] = useState<Set<string>>(new Set());

  if (data !== previous) {
    setPrevious(data);
    // On the very first load there's nothing to compare with, so nothing flashes.
    const before = new Set((previous ?? []).map(changeId));
    setNewIds(
      previous === undefined
        ? new Set()
        : new Set((data ?? []).map(changeId).filter((id) => !before.has(id))),
    );
  }

  return (
    <section className="card">
      <div className="card-header">
        <h2>Recent changes</h2>
        <span className="updated">
          {updatedAt ? `Updated ${updatedAt.toLocaleTimeString()}` : "Loading..."}
        </span>
      </div>

      {error && <p className="error-banner">Can't reach the API: {error}</p>}

      {data && data.length === 0 && <p className="empty">No changes synced yet.</p>}

      {data && data.length > 0 && (
        <div className="scroll">
          <table>
            <thead>
              <tr>
                <th>Synced</th>
                <th>Table</th>
                <th>Key</th>
                <th>Detail</th>
                <th className="number">Revision</th>
              </tr>
            </thead>
            <tbody>
              {data.map((change) => {
                const id = changeId(change);
                const isNew = newIds.has(id);
                return (
                  <tr key={id} className={isNew ? "row-new" : undefined}>
                    <td>{formatTime(change.syncedAt)}</td>
                    <td>{change.table}</td>
                    <td className="mono">{change.key}</td>
                    <td>
                      {change.deleted ? (
                        <span className="badge badge-failing">Deleted</span>
                      ) : (
                        change.summary
                      )}
                    </td>
                    <td className="number mono">{change.revision}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
    </section>
  );
}
