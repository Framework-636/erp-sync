import "./App.css";
import { TableStatusView } from "./components/TableStatusView";

// The whole dashboard: one section per view. Recent changes (#52) and failures (#54) come next.
function App() {
  return (
    <main className="page">
      <header>
        <h1>ERP Sync</h1>
        <p className="subtitle">Live view of the on-prem ERP to cloud sync</p>
      </header>

      <TableStatusView />
    </main>
  );
}

export default App;
