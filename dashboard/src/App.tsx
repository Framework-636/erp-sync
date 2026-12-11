import "./App.css";

// The whole dashboard, for now. Later issues replace the placeholder
// with three sections: table status (#50), recent changes (#52) and failures (#54).
function App() {
  return (
    <main className="page">
      <header>
        <h1>ERP Sync</h1>
        <p className="subtitle">Live view of the on-prem ERP to cloud sync</p>
      </header>

      <section className="card">
        <h2>Coming soon</h2>
        <p>Table status, recent changes and failures will appear here.</p>
      </section>
    </main>
  );
}

export default App;
