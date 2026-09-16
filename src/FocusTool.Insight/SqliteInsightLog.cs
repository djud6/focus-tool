using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using FocusTool.Contracts.Insight;
using Microsoft.Data.Sqlite;

namespace FocusTool.Insight;

/// <summary>
/// The scoreboard's storage.
/// </summary>
/// <remarks>
/// Its own database, separate from both the enforcement state and the personal
/// data, because it is the one place that legitimately holds both. Keeping it
/// apart is what lets the two sides stay unable to see each other while something
/// still reports on both.
/// </remarks>
public sealed class InsightDatabase
{
    private readonly string _connectionString;

    public InsightDatabase(string databasePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);

        DatabasePath = databasePath;

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = true
        }.ToString();
    }

    public string DatabasePath { get; }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "FocusTool",
        "insight.db");

    public async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken = default)
    {
        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var pragma = connection.CreateCommand();
        pragma.CommandText = "PRAGMA journal_mode = WAL;";
        await pragma.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

        return connection;
    }

    public async Task InitialiseAsync(CancellationToken cancellationToken = default)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(DatabasePath));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            CREATE TABLE IF NOT EXISTS insight_event (
                id           TEXT PRIMARY KEY,
                trusted_utc  TEXT NOT NULL,
                category     TEXT NOT NULL,
                kind         TEXT NOT NULL,
                tags_json    TEXT NOT NULL,
                value        REAL NULL
            );

            CREATE INDEX IF NOT EXISTS ix_insight_time ON insight_event (trusted_utc);
            CREATE INDEX IF NOT EXISTS ix_insight_kind ON insight_event (category, kind);
            """;

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// Writes events. Both sides of the product depend on this and nothing else.
/// </summary>
/// <remarks>
/// Append-only, with no update or delete path at all. Tamper events in particular
/// are only worth recording if they cannot be quietly removed afterwards, and the
/// simplest way to guarantee that is to have no code that removes them.
/// </remarks>
public sealed class SqliteInsightSink : IInsightSink
{
    private readonly InsightDatabase _database;

    public SqliteInsightSink(InsightDatabase database) =>
        _database = database ?? throw new ArgumentNullException(nameof(database));

    public async ValueTask RecordAsync(InsightEvent insightEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(insightEvent);

        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO insight_event (id, trusted_utc, category, kind, tags_json, value)
            VALUES ($id, $trustedUtc, $category, $kind, $tags, $value)
            ON CONFLICT (id) DO NOTHING;
            """;

        command.Parameters.AddWithValue("$id", insightEvent.Id.ToString("N"));
        command.Parameters.AddWithValue(
            "$trustedUtc", insightEvent.TrustedUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$category", insightEvent.Category);
        command.Parameters.AddWithValue("$kind", insightEvent.Kind);
        command.Parameters.AddWithValue("$tags", JsonSerializer.Serialize(insightEvent.Tags));
        command.Parameters.AddWithValue(
            "$value", insightEvent.Value.HasValue ? insightEvent.Value.Value : DBNull.Value);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// Reads events. Referenced only by this assembly, which is the whole point.
/// </summary>
public sealed class SqliteInsightReader : IInsightReader
{
    private readonly InsightDatabase _database;

    public SqliteInsightReader(InsightDatabase database) =>
        _database = database ?? throw new ArgumentNullException(nameof(database));

    public async IAsyncEnumerable<InsightEvent> QueryAsync(
        InsightQuery query,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT id, trusted_utc, category, kind, tags_json, value
            FROM insight_event
            WHERE trusted_utc >= $from AND trusted_utc <= $to
              AND ($category IS NULL OR category = $category)
              AND ($kind IS NULL OR kind = $kind)
            ORDER BY trusted_utc;
            """;

        command.Parameters.AddWithValue(
            "$from", query.FromUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue(
            "$to", query.ToUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$category", (object?)query.Category ?? DBNull.Value);
        command.Parameters.AddWithValue("$kind", (object?)query.Kind ?? DBNull.Value);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var tags = JsonSerializer.Deserialize<Dictionary<string, string>>(reader.GetString(4)) ?? [];

            yield return new InsightEvent(
                Guid.ParseExact(reader.GetString(0), "N"),
                DateTimeOffset.Parse(reader.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                reader.GetString(2),
                reader.GetString(3),
                tags,
                reader.IsDBNull(5) ? null : reader.GetDouble(5));
        }
    }
}
