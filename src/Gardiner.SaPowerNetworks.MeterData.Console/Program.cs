using System.CommandLine;
using Gardiner.SaPowerNetworks.MeterData;

// Simple console runner for the Gardiner.SaPowerNetworks.MeterData library.
//
// Credentials are read from (in order of precedence):
//   1. command line args:  --email <email> --password <password>
//   2. environment vars:   SAPN_EMAIL, SAPN_PASSWORD
//
// Optional date window:
//   --start yyyy-MM-dd  --end yyyy-MM-dd   (defaults: last 2 days)
//
// Optional output file:
//   --file <path>   (writes CSV to the given file instead of the console)

var emailOption = new Option<string?>("--email")
{
    Description = "Portal login email. Falls back to the SAPN_EMAIL environment variable.",
};

var passwordOption = new Option<string?>("--password")
{
    Description = "Portal login password. Falls back to the SAPN_PASSWORD environment variable.",
};

var startOption = new Option<DateTime?>("--start")
{
    Description = "Start date (yyyy-MM-dd). Defaults to 2 days before --end.",
};

var endOption = new Option<DateTime?>("--end")
{
    Description = "End date (yyyy-MM-dd). Defaults to today.",
};

var debugOption = new Option<bool>("--debug")
{
    Description = "Log raw Visualforce remoting RPC request/response bodies.",
};

var fileOption = new Option<FileInfo?>("--file")
{
    Description = "Save the CSV output to this file instead of writing it to the console.",
};

var rootCommand = new RootCommand("Fetches SA Power Networks meter interval data.")
{
    emailOption,
    passwordOption,
    startOption,
    endOption,
    debugOption,
    fileOption,
};

rootCommand.SetAction(async (parseResult, cancellationToken) =>
{
    var email = parseResult.GetValue(emailOption) ?? Environment.GetEnvironmentVariable("SAPN_EMAIL");
    var password = parseResult.GetValue(passwordOption) ?? Environment.GetEnvironmentVariable("SAPN_PASSWORD");

    if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
    {
        Console.Error.WriteLine(
            "Missing credentials. Provide --email/--password or set SAPN_EMAIL/SAPN_PASSWORD. Use single quotes to avoid shell interpolation of special characters in the password.");
        return 1;
    }

    var end = parseResult.GetValue(endOption) ?? DateTime.Today;
    var start = parseResult.GetValue(startOption) ?? end.AddDays(-2);
    var debug = parseResult.GetValue(debugOption);
    var file = parseResult.GetValue(fileOption);

    Console.WriteLine($"Logging in as {email}...");

    Action<string>? debugLog = debug ? msg => Console.Error.WriteLine($"[debug] {msg}") : null;

    try
    {
        using var login = await Login.CreateAsync(email, password, debugLog: debugLog);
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
        if (file is not null)
        {
            if (assignments.Count == 1)
            {
                var meter = new Meter(assignments[0].Nmi, login);
                var rawDetailedCsv = await meter.DownloadDetailedCsvAsync(start, end, cancellationToken);
                await File.WriteAllTextAsync(file.FullName, rawDetailedCsv, cancellationToken);
                Console.WriteLine($"Saved detailed NEM12 CSV to {file.FullName}");
            }
            else
            {
                var table = await login.GetAllDataAsync(start, end, cancellationToken);
                Console.WriteLine($"Retrieved {table.RowCount} rows across {table.Channels.Count} channel(s):");
                Console.WriteLine($"Channels: {string.Join(", ", table.Channels)}");
                Console.WriteLine();
                await File.WriteAllTextAsync(file.FullName, table.ToString(), cancellationToken);
                Console.WriteLine($"Saved merged table CSV to {file.FullName} (multiple NMIs; raw detailed export is single-NMI only)");
            }
        }
        else
        {
            var table = await login.GetAllDataAsync(start, end, cancellationToken);
            Console.WriteLine($"Retrieved {table.RowCount} rows across {table.Channels.Count} channel(s):");
            Console.WriteLine($"Channels: {string.Join(", ", table.Channels)}");
            Console.WriteLine();
            Console.WriteLine(table);
        }

        return 0;
    }
    catch (LoginException ex)
    {
        Console.Error.WriteLine($"Login failed: {ex.Message}");
        return 2;
    }
    catch (PasswordChangeRequiredException ex)
    {
        Console.Error.WriteLine(ex.Message);
        return 3;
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
});

var parseResult = rootCommand.Parse(args);
return await parseResult.InvokeAsync();
