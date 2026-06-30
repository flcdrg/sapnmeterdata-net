# Copilot instructions

A .NET 10 library (`Gardiner.SaPowerNetworks.MeterData`) that scrapes the SA Power Networks
customer portal to retrieve electricity meter interval data and return it as a time-indexed table.

## Build, test, lint

- Build: `dotnet build`
- Test (all): `dotnet test`
- Run a single test: `dotnet test -- --filter-method "*FullFlow_LoginGetNmisAndFetchData"`
  (the project uses the Microsoft.Testing.Platform runner with xUnit v3, so test filters go
  **after `--`**; use `--filter-class`/`--filter-namespace`/`--filter-method`, not the legacy
  `dotnet test --filter`).
- Run the console app: `dotnet run --project src/Gardiner.SaPowerNetworks.MeterData.Console -- --email you@example.com --password 'pw' [--start yyyy-MM-dd --end yyyy-MM-dd] [--debug]`
- SDK is pinned via `global.json` (10.0.301). There is no separate lint step.

## Architecture / data flow

The portal is a Salesforce Visualforce app; there is no real API. The whole library is built
around scraping HTML and replaying the browser's Visualforce **remoting RPC** calls.

End-to-end flow (read these files together to understand it):

1. `Login.CreateAsync` — POSTs the login form (ViewState + ViewStateMAC harvested from the page)
   to `CADSiteLogin`, then follows the `frontdoor.jsp` `handleRedirect` link to establish the
   Salesforce app session. Holds a cookie-aware `HttpClient`.
2. To call any portal method, the library fetches a hosting apex page, extracts the embedded
   Visualforce **"data keys"** JSON blob (`PortalParsing.ExtractVfJson`), and resolves the
   per-method remoting context (CSRF, authorization, ns, ver, service) via
   `SalesforceDataKeys.ResolveMethod`. The same method name can appear under several controllers —
   **the last one wins** (it carries the correct account context).
3. `Login.InvokeRpcAsync` builds the remoting body (`BuildRpcBody`) and POSTs it to the resolved
   service endpoint with the `X-User-Agent: Visualforce-Remoting` header.
4. `Login.GetNmiAssignmentsAsync` calls `getNmiAssignments` on the energy dashboard page.
   `Meter.GetDataAsync` calls `downloadNMIData` on `CADRequestMeterData`, in ~90-day blocks, to
   get NEM12 CSV text.
5. `Nem12Parser` turns NEM12 text into a `NemData` model, then into a `MeterDataTable`.
   `MeterData.GetAllAsync` / `MeterDataTable.Merge`/`Combine` align multiple meters/blocks onto a
   shared timeline.

### Key conventions

- **Salesforce RPC error handling**: remoting errors come back as HTTP 200 with an array element
  `{"type":"exception","message":...}`. Always check for this (see `ThrowIfSalesforceError` /
  `Meter.ExtractResults`) rather than relying on status codes. Failures throw `LoginException`,
  `AuthException`, or `FetchException` (see `Exceptions.cs`).
- **Brittle string slicing is intentional**: `PortalParsing` relies on exact markers
  (`.handleRedirect('`, `{"vf":{"vid":"`, `"}));`). The portal emits JSON with `service` last so
  the page ends in `"}));` — tests in `IntegrationFlowTests` reproduce this ordering. Preserve it
  when editing parsing or test fixtures.
- **Pure parsing is separated from networking** (`PortalParsing`, `SalesforceDataKeys`,
  `Nem12Parser` are static and side-effect free) so they can be unit tested without HTTP.
- **`MeterDataTable` is immutable**; mutating operations (`Merge`, `RemoveEmptyChannels`,
  `Combine`) return new instances. Channels are keyed by `ChannelKey(Meter, Channel)` where
  Channel is the NEM12 NMI suffix (e.g. `E1`).
- **Testing HTTP**: pass a custom `HttpMessageHandler` to `Login.CreateAsync` (the `handler`
  parameter) to mock the portal — see `MockPortalHandler` in `IntegrationFlowTests`. When `handler`
  is supplied the `Login` does not own/dispose the `HttpClient`.
- Internals are exposed to the test project via `InternalsVisibleTo`; prefer testing `internal`
  helpers directly over reaching through the public API.
- Set `Login.DebugLog` (or `--debug` in the console) to trace the raw RPC request/response bodies
  when diagnosing portal changes.

### Captured portal traffic

`*.har` files in the repo root are real browser captures used as a reference for the scraping
flow. They are gitignored and **contain live session data — never commit them**.
