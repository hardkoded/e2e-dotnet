// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

#:sdk Microsoft.NET.Sdk.Web

// The Ledger demo the sample tests drive: a small personal finance app served from memory, so the tests need no network.
// Start it with `dotnet run site/server.cs --urls http://localhost:5198`; the sample's e2e.config.json does that for you.
var app = WebApplication.CreateBuilder(args).Build();

const string Style = """
<style>
  body { font-family: system-ui, sans-serif; margin: 0; }
  header { display: flex; gap: 1rem; align-items: center; padding: .75rem 1.5rem; background: #1f2937; color: #fff; }
  header a { color: #fff; }
  main { padding: 1.5rem; }
  #demo-banner { background: #fef3c7; padding: .5rem 1.5rem; }
  table { border-collapse: collapse; }
  td, th { border: 1px solid #ccc; padding: .25rem .75rem; text-align: left; }
</style>
""";

static string Page(string title, string body) =>
    $$"""
<!doctype html>
<html lang="en">
<head><meta charset="utf-8"><title>Ledger - {{title}}</title>{{Style}}</head>
<body>
  <header><strong>Ledger</strong><nav><a href="/">Dashboard</a> <a href="/transactions">Transactions</a></nav></header>
  <div id="demo-banner" data-testid="demo-banner">Local demo: this sample household lives in memory.</div>
  <main>{{body}}</main>
</body>
</html>
""";

app.MapGet("/", () => Results.Content(
        Page(
            "Dashboard",
            """
  <h1>Dashboard</h1>
  <section><h2>Net worth</h2><p>$128,400</p></section>
  <section><h2>Recent activity</h2><p>Five transactions this week.</p></section>
"""
        ),
        "text/html"
    ));

app.MapGet("/transactions", () => Results.Content(
        Page(
            "Transactions",
            """
  <h1>Transactions</h1>
  <p>
    <label for="category">Category</label>
    <select id="category">
      <option value="">All categories</option>
      <option>Groceries</option>
      <option>Rent</option>
      <option>Salary</option>
      <option>Transport</option>
    </select>
    <button id="filter" type="button">Filter</button>
  </p>
  <p id="empty" hidden>No transactions match.</p>
  <table>
    <thead><tr><th>Date</th><th>Description</th><th>Category</th><th>Amount</th></tr></thead>
    <tbody id="rows">
      <tr><td>2026-11-28</td><td>Market</td><td>Groceries</td><td>-$82.10</td></tr>
      <tr><td>2026-11-27</td><td>Bus pass</td><td>Transport</td><td>-$40.00</td></tr>
      <tr><td>2026-11-25</td><td>Corner shop</td><td>Groceries</td><td>-$14.75</td></tr>
      <tr><td>2026-11-20</td><td>November rent</td><td>Rent</td><td>-$1,450.00</td></tr>
      <tr><td>2026-11-15</td><td>Paycheck</td><td>Salary</td><td>$3,900.00</td></tr>
    </tbody>
  </table>
  <script>
    document.getElementById('filter').addEventListener('click', () => {
      const category = document.getElementById('category').value;
      let shown = 0;
      for (const row of document.querySelectorAll('#rows tr')) {
        const match = !category || row.cells[2].textContent === category;
        row.hidden = !match;
        if (match) shown++;
      }
      document.getElementById('empty').hidden = shown > 0;
    });
  </script>
"""
        ),
        "text/html"
    ));

app.Run();
