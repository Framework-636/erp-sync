import "./App.css";
import { RecentChangesView } from "./components/RecentChangesView";
import { TableStatusView } from "./components/TableStatusView";

// The whole dashboard: one section per view. Failures (#54) comes next.
function App() {
  return (
    <main className="page">
      <header>
        <h1>ERP Sync</h1>
        <p className="subtitle">Live view of the on-prem ERP to cloud sync</p>
      </header>

      <TableStatusView />
      <RecentChangesView />
    </main>
  );
}

export default App;
