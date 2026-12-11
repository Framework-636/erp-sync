import { getTableStatus } from "../api/client";
import type { TableStatus } from "../api/types";
import { formatDuration, formatNumber, formatTime } from "../format";
import { usePolling } from "../hooks/usePolling";

// A table more than this far behind is flagged, even if nothing has failed.
// The bridge runs every 15 s, so a minute means several cycles were missed.
const BEHIND_WARNING_SECONDS = 60;

type Health = "ok" | "behind" | "failing" | "waiting";

function healthOf(table: TableStatus): Health {
  if (table.lastError !== null) return "failing";
  if (table.secondsBehind === null) return "waiting";
  if (table.secondsBehind > BEHIND_WARNING_SECONDS) return "behind";
  return "ok";
}

const healthLabel: Record<Health, string> = {
  ok: "In sync",
  behind: "Behind",
  failing: "Failing",
  waiting: "No runs yet",
};

/** Per-table status (#50): row count, last sync time and seconds behind, refreshed every 5 s. */
export function TableStatusView() {
  const { data, error, updatedAt } = usePolling(getTableStatus, 5000);

  return (
    <section className="card">
      <div className="card-header">
        <h2>Table status</h2>
        <span className="updated">
          {updatedAt ? `Updated ${updatedAt.toLocaleTimeString()}` : "Loading..."}
        </span>
      </div>

      {error && <p className="error-banner">Can't reach the API: {error}</p>}

      {data && (
        <table>
          <thead>
            <tr>
              <th>Table</th>
              <th className="number">Rows</th>
              <th className="number">Deleted</th>
              <th>Last sync</th>
              <th className="number">Behind</th>
              <th>Status</th>
            </tr>
          </thead>
          <tbody>
            {/* .map turns each table's data into one <tr>. React needs a unique "key" per row. */}
            {data.map((table) => {
              const health = healthOf(table);
              return (
                <tr key={table.table}>
                  <td>{table.table}</td>
                  <td className="number">{formatNumber(table.rowCount)}</td>
                  <td className="number">{formatNumber(table.deletedCount)}</td>
                  <td>{formatTime(table.lastSuccessAt)}</td>
                  <td className="number">
                    {table.secondsBehind === null ? "-" : formatDuration(table.secondsBehind)}
                  </td>
                  <td>
                    <span className={`badge badge-${health}`} title={table.lastError ?? undefined}>
                      {healthLabel[health]}
                    </span>
                  </td>
                </tr>
              );
            })}
          </tbody>
        </table>
      )}
    </section>
  );
}
