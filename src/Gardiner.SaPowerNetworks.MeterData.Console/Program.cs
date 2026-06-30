using System.Globalization;
using Gardiner.SaPowerNetworks.MeterData;

// Simple console runner for the Gardiner.SaPowerNetworks.MeterData library.
//
// Credentials are read from (in order of precedence):
//   1. command line args:  --email <email> --password <password>
//   2. environment vars:   SAPN_EMAIL, SAPN_PASSWORD
//
// Optional date window:
//   --start yyyy-MM-dd  --end yyyy-MM-dd   (defaults: last 2 days)

var options = ParseArgs(args);

var email = options.GetValueOrDefault("email") ?? Environment.GetEnvironmentVariable("SAPN_EMAIL");
var password = options.GetValueOrDefault("password") ?? Environment.GetEnvironmentVariable("SAPN_PASSWORD");

if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
{
    Console.Error.WriteLine(
        "Missing credentials. Provide --email/--password or set SAPN_EMAIL/SAPN_PASSWORD.");
    return 1;
}

var end = ParseDate(options.GetValueOrDefault("end")) ?? DateTime.Today;
var start = ParseDate(options.GetValueOrDefault("start")) ?? end.AddDays(-2);

Console.WriteLine($"Logging in as {email}...");

var debug = options.ContainsKey("debug") || args.Contains("--debug");
Action<string>? debugLog = debug ? msg => Console.Error.WriteLine($"[debug] {msg}") : null;

try
{
    using var login = await Login.CreateAsync(email!, password!, debugLog: debugLog);
    Console.WriteLine("Logged in successfully.");

    var assignments = await login.GetNmiAssignmentsAsync();
    Console.WriteLine($"Found {assignments.Count} NMI(s):");
    foreach (var a in assignments)
    {
        var location = string.Join(" ", new[] { a.SupplyStreet, a.SupplySuburb, a.SupplyPostcode }
            .Where(s => !string.IsNullOrWhiteSpace(s)));
        Console.WriteLine($"  {a.Nmi}  {a.Description ?? a.MeterTypeDescription}  {location}".TrimEnd());
    }

    Console.WriteLine($"Fetching data from {start:yyyy-MM-dd} to {end:yyyy-MM-dd}...");
    var table = await login.GetAllDataAsync(start, end);

    Console.WriteLine($"Retrieved {table.RowCount} rows across {table.Channels.Count} channel(s):");
    Console.WriteLine($"Channels: {string.Join(", ", table.Channels)}");
    Console.WriteLine();
    Console.WriteLine(table);
    return 0;
}
catch (LoginException ex)
{
    Console.Error.WriteLine($"Login failed: {ex.Message}");
    return 2;
}
catch (AuthException ex)
{
    Console.Error.WriteLine($"Authorization failed: {ex.Message}");
    return 3;
}
catch (FetchException ex)
{
    Console.Error.WriteLine($"Fetch failed: {ex.Message}");
    return 4;
}

static Dictionary<string, string> ParseArgs(string[] args)
{
    var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    for (var i = 0; i < args.Length - 1; i++)
    {
        if (args[i].StartsWith("--", StringComparison.Ordinal))
        {
            result[args[i][2..]] = args[i + 1];
            i++;
        }
    }

    return result;
}

static DateTime? ParseDate(string? value) =>
    DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt) ? dt : null;
