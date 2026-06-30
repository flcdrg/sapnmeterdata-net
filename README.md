# sapnmeterdata-net
SA Power Networks meter data with .NET

A .NET translation of the Python [`sapnmeterdata`](https://github.com/bfulham/sapnmeterdata)
library (including the NEM12 parsing it relied on from
[`nemreader`](https://github.com/aguinane/nem-reader)). It logs in to the SA Power Networks
customer portal, lists your NMIs, and downloads interval meter data as a time-indexed data frame.

## Projects

| Project | Description |
| --- | --- |
| `src/SapnMeterData` | The class library. |
| `src/SapnMeterData.Console` | A console runner for trying the library against your account. |
| `tests/SapnMeterData.Tests` | xUnit v3 unit + integration tests. |

## Usage

```csharp
using SapnMeterData;

using var login = await Login.CreateAsync("you@example.com", "your-password");

// List the NMIs assigned to the account (NMIs are strings, e.g. "20012522987")
IReadOnlyList<string> nmis = await login.GetNmisAsync();

// Or get richer per-NMI metadata (address, meter serial, description, ...)
IReadOnlyList<NmiAssignment> assignments = await login.GetNmiAssignmentsAsync();

// Fetch and merge interval data for all NMIs over a date window
MeterDataFrame data = await login.GetAllDataAsync(
    start: DateTime.Today.AddDays(-7),
    end: DateTime.Today);

Console.WriteLine(data); // CSV-style dump: t_start + one column per (meter, channel)

// Or work with a single meter
var meter = new Meter(nmis[0], login);
MeterDataFrame oneMeter = await meter.GetDataAsync(
    DateTime.Today.AddDays(-2), DateTime.Today);
```

### API overview

- `Login.CreateAsync(email, password)` – performs the portal login handshake and returns an
  authenticated session. Throws `LoginException` / `AuthException` on failure.
- `Login.GetNmisAsync()` – returns the account's NMIs (as strings).
- `Login.GetNmiAssignmentsAsync()` – returns the account's NMIs with metadata (`NmiAssignment`).
- `Login.GetAllDataAsync(start, end)` – fetches and merges data for all NMIs.
- `Meter.GetDataAsync(start, end)` – interval data for one NMI.
- `MeterData.GetAllAsync(...)` – merge data across an explicit set of meters or NMIs.
- `MeterDataFrame` – a lightweight, time-indexed frame with `(meter, channel)` columns.
- `Nem12Parser` – standalone NEM12 parser producing per-NMI wide frames.

## Running the console app

Credentials are read from `--email`/`--password` arguments or the `SAPN_EMAIL` /
`SAPN_PASSWORD` environment variables. An optional date window can be supplied with
`--start`/`--end` (`yyyy-MM-dd`).

```bash
dotnet run --project src/SapnMeterData.Console -- \
  --email you@example.com --password 'your-password' \
  --start 2025-06-01 --end 2025-06-07
```

## Building and testing

```bash
dotnet build
dotnet test
```

## License

MIT. See [LICENSE](LICENSE).
