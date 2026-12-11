import "./App.css";
import { FailuresView } from "./components/FailuresView";
import { RecentChangesView } from "./components/RecentChangesView";
import { TableStatusView } from "./components/TableStatusView";

// The whole dashboard: one section per view.
function App() {
  return (
    <main className="page">
      <header>
        <h1>ERP Sync</h1>
        <p className="subtitle">Live view of the on-prem ERP to cloud sync</p>
      </header>

      <TableStatusView />
      <RecentChangesView />
      <FailuresView />
    </main>
  );
}

export default App;
