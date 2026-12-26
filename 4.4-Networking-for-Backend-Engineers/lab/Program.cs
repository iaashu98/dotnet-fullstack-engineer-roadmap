using System.Net;
using System.Net.Sockets;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var dbHost = Environment.GetEnvironmentVariable("DB_HOST") ?? "db";
var dbPort = int.TryParse(Environment.GetEnvironmentVariable("DB_PORT"), out var configuredPort)
    ? configuredPort
    : 5432;
var dbName = Environment.GetEnvironmentVariable("DB_NAME") ?? "network_lab";
var dbUser = Environment.GetEnvironmentVariable("DB_USER") ?? "lab";
var dbPassword = Environment.GetEnvironmentVariable("DB_PASSWORD") ?? "lab_password";

app.MapGet("/", () => Results.Ok(new
{
    app = "Networking Lab API",
    tryThese = new[] { "/diag", "/messages" }
}));

app.MapGet("/diag", async (CancellationToken cancellationToken) =>
{
    IPAddress[]? addresses = null;
    string? dnsError = null;
    try
    {
        addresses = await Dns.GetHostAddressesAsync(dbHost, cancellationToken);
    }
    catch (Exception ex)
    {
        dnsError = $"{ex.GetType().Name}: {ex.Message}";
    }

    var tcpConnected = false;
    string? tcpError = null;
    try
    {
        using var tcp = new TcpClient();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        await tcp.ConnectAsync(dbHost, dbPort, timeout.Token);
        tcpConnected = true;
    }
    catch (Exception ex)
    {
        tcpError = $"{ex.GetType().Name}: {ex.Message}";
    }

    var databaseQuerySucceeded = false;
    string? databaseError = null;
    string? databaseTimeUtc = null;
    try
    {
        var connectionString = new NpgsqlConnectionStringBuilder
        {
            Host = dbHost,
            Port = dbPort,
            Database = dbName,
            Username = dbUser,
            Password = dbPassword,
            Timeout = 2,
            CommandTimeout = 2
        }.ConnectionString;

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("select now() at time zone 'utc'", connection);
        var result = await command.ExecuteScalarAsync(cancellationToken);
        databaseTimeUtc = result?.ToString();
        databaseQuerySucceeded = true;
    }
    catch (Exception ex)
    {
        databaseError = $"{ex.GetType().Name}: {ex.Message}";
    }

    return Results.Ok(new
    {
        apiContainer = Environment.MachineName,
        target = new { hostname = dbHost, port = dbPort, database = dbName },
        dns = new { succeeded = addresses is not null, addresses = addresses?.Select(address => address.ToString()), error = dnsError },
        tcp = new { connected = tcpConnected, error = tcpError },
        postgres = new { querySucceeded = databaseQuerySucceeded, serverTimeUtc = databaseTimeUtc, error = databaseError }
    });
});

app.MapGet("/messages", async (CancellationToken cancellationToken) =>
{
    var connectionString = new NpgsqlConnectionStringBuilder
    {
        Host = dbHost,
        Port = dbPort,
        Database = dbName,
        Username = dbUser,
        Password = dbPassword,
        Timeout = 2,
        CommandTimeout = 2
    }.ConnectionString;

    try
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand("select id, message from lab_messages order by id", connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var messages = new List<object>();
        while (await reader.ReadAsync(cancellationToken))
        {
            messages.Add(new { id = reader.GetInt32(0), message = reader.GetString(1) });
        }

        return (IResult)Results.Ok(messages);
    }
    catch (Exception ex)
    {
        return (IResult)Results.Problem(
            title: "The API could not read from PostgreSQL",
            detail: $"{ex.GetType().Name}: {ex.Message}",
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.Run();
