import { getFailures } from "../api/client";
import { formatDateTime, formatDuration } from "../format";
import { usePolling } from "../hooks/usePolling";

const SHOW = 20;

// If the API got the report this much later than the run started, the API was probably
// down at the time and the bridge sent the report afterwards (its run queue from #40).
const LATE_REPORT_SECONDS = 60;

function loadFailures(signal: AbortSignal) {
  return getFailures(signal, SHOW);
}

/** Failures (#54): the most recent failed sync runs, with their error and time. */
export function FailuresView() {
  const { data, error, updatedAt } = usePolling(loadFailures, 5000);

  return (
    <section className="card">
      <div className="card-header">
        <h2>Failures</h2>
        <span className="updated">
          {updatedAt ? `Updated ${updatedAt.toLocaleTimeString()}` : "Loading..."}
        </span>
      </div>

      {error && <p className="error-banner">Can't reach the API: {error}</p>}

      {data && data.length === 0 && <p className="empty">No failed runs. Every sync has worked.</p>}

      {data && data.length > 0 && (
        <div className="scroll">
          <table>
            <thead>
              <tr>
                <th>When</th>
                <th>Table</th>
                <th>Error</th>
                <th className="number">Took</th>
              </tr>
            </thead>
            <tbody>
              {data.map((run) => {
                // Date.parse turns ISO text into milliseconds, so two times can be subtracted.
                const lateBySeconds = (Date.parse(run.receivedAt) - Date.parse(run.startedAt)) / 1000;
                return (
                  <tr key={run.runId}>
                    <td className="nowrap">{formatDateTime(run.startedAt)}</td>
                    <td>{run.table}</td>
                    <td className="error-text">
                      {run.error}
                      {lateBySeconds > LATE_REPORT_SECONDS && (
                        <div className="note">Reported {formatDuration(lateBySeconds)} later</div>
                      )}
                    </td>
                    <td className="number nowrap">{formatDuration(run.durationMs / 1000)}</td>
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
