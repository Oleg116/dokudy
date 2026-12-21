using Microsoft.Data.Sqlite;

namespace Dokudy.Api.Events;

public enum EventType { Visit, Search, BookingClick }

/// <summary>An anonymous event. It deliberately has no IP address, name or email.</summary>
public sealed record AppEvent(
    EventType Type,
    Guid? SessionId = null,
    string? City = null,
    string? Origin = null,
    int? BudgetFrom = null,
    int? People = null,
    int? Nights = null,
    int? Results = null);

public interface IEventStore
{
    Task SaveAsync(AppEvent appEvent, CancellationToken ct = default);
}

public sealed class SqliteEventStore : IEventStore
{
    private readonly string _connectionString;

    public SqliteEventStore(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = path }.ToString();

        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA journal_mode = WAL;
            CREATE TABLE IF NOT EXISTS events (
                id INTEGER PRIMARY KEY,
                created_at TEXT NOT NULL,
                type TEXT NOT NULL,
                session_id TEXT,
                city TEXT,
                origin TEXT,
                budget_from INTEGER,
                people INTEGER,
                nights INTEGER,
                results INTEGER
            );
            CREATE INDEX IF NOT EXISTS ix_events_type_created_at ON events (type, created_at);
            """;
        command.ExecuteNonQuery();
    }

    public async Task SaveAsync(AppEvent e, CancellationToken ct = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO events (created_at, type, session_id, city, origin, budget_from, people, nights, results)
            VALUES ($createdAt, $type, $sessionId, $city, $origin, $budgetFrom, $people, $nights, $results);
            """;
        Add("$createdAt", DateTime.UtcNow.ToString("O"));
        Add("$type", e.Type.ToString());
        Add("$sessionId", e.SessionId?.ToString());
        Add("$city", e.City);
        Add("$origin", e.Origin);
        Add("$budgetFrom", e.BudgetFrom);
        Add("$people", e.People);
        Add("$nights", e.Nights);
        Add("$results", e.Results);
        await command.ExecuteNonQueryAsync(ct);

        void Add(string name, object? value) => command.Parameters.AddWithValue(name, value ?? DBNull.Value);
    }
}
