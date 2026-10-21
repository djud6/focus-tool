using Microsoft.Data.Sqlite;

namespace FocusTool.Enforcement.Storage;

/// <summary>
/// Opens and migrates the enforcement database.
/// </summary>
/// <remarks>
/// Rule revisions are append-only. A change writes a new row rather than
/// overwriting the previous one, which buys three things at almost no cost: the
/// version token that makes concurrent writes fail loudly rather than silently,
/// a crash mid-write that can never leave a half-written current state, and a
/// history that the audit chain will later sign.
/// </remarks>
public sealed class EnforcementDatabase
{
    private const int CurrentSchemaVersion = 1;

    private readonly string _connectionString;

    public EnforcementDatabase(string databasePath)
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

    /// <summary>The default location. Under ProgramData so it survives user profile changes.</summary>
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "FocusTool",
        "state.db");

    public async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken = default)
    {
        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        // Write-ahead logging keeps a reader from blocking the reconciliation loop,
        // and makes a crash mid-write recoverable rather than corrupting the file.
        await ExecuteAsync(connection, "PRAGMA journal_mode = WAL;", cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, "PRAGMA foreign_keys = ON;", cancellationToken).ConfigureAwait(false);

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

        await ExecuteAsync(connection,
            """
            CREATE TABLE IF NOT EXISTS schema_version (
                version INTEGER NOT NULL
            );

            CREATE TABLE IF NOT EXISTS rule_set_revision (
                seq          INTEGER PRIMARY KEY AUTOINCREMENT,
                version      TEXT    NOT NULL UNIQUE,
                rules_json   TEXT    NOT NULL,
                saved_at_utc TEXT    NULL
            );

            CREATE TABLE IF NOT EXISTS time_anchor (
                id             INTEGER PRIMARY KEY CHECK (id = 1),
                high_water_utc TEXT    NOT NULL
            );

            CREATE TABLE IF NOT EXISTS commitment_lock (
                id                    INTEGER PRIMARY KEY CHECK (id = 1),
                hash                  BLOB    NULL,
                salt                  BLOB    NULL,
                iterations            INTEGER NOT NULL DEFAULT 0,
                edit_window_closes_at TEXT    NULL
            );

            CREATE TABLE IF NOT EXISTS unlock_request (
                id                        TEXT    PRIMARY KEY,
                proposed_rules_json       TEXT    NOT NULL,
                base_version              TEXT    NOT NULL,
                proposal_fingerprint      TEXT    NOT NULL,
                requested_at_trusted_utc  TEXT    NULL,
                elapsed_seconds           INTEGER NOT NULL,
                last_credited_trusted_utc TEXT    NULL
            );

            CREATE TABLE IF NOT EXISTS uninstall_request (
                id                            INTEGER PRIMARY KEY CHECK (id = 1),
                request_id                    TEXT    NOT NULL,
                requested_at_trusted_utc      TEXT    NULL,
                elapsed_ticks                 INTEGER NOT NULL,
                last_monotonic_ticks          INTEGER NOT NULL,
                last_trusted_utc              TEXT    NULL,
                elapsed_ticks_at_last_trusted INTEGER NOT NULL
            );

            CREATE TABLE IF NOT EXISTS unlock_wait (
                request_id         TEXT PRIMARY KEY,
                effective_at_local TEXT NOT NULL,
                timer_json         TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS break_state (
                id         INTEGER PRIMARY KEY CHECK (id = 1),
                state_json TEXT    NOT NULL
            );
            """,
            cancellationToken).ConfigureAwait(false);

        await using (var versionCommand = connection.CreateCommand())
        {
            versionCommand.CommandText = "SELECT COUNT(*) FROM schema_version;";
            var rows = Convert.ToInt64(await versionCommand.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false));

            if (rows == 0)
            {
                await ExecuteAsync(connection,
                    $"INSERT INTO schema_version (version) VALUES ({CurrentSchemaVersion});",
                    cancellationToken).ConfigureAwait(false);
            }
        }

        // Seed an empty revision so that loading never has to invent a version
        // token for the "nothing has ever been saved" case.
        await using var seedCheck = connection.CreateCommand();
        seedCheck.CommandText = "SELECT COUNT(*) FROM rule_set_revision;";
        var revisions = Convert.ToInt64(await seedCheck.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false));

        if (revisions == 0)
        {
            await using var seed = connection.CreateCommand();
            seed.CommandText =
                """
                INSERT INTO rule_set_revision (version, rules_json, saved_at_utc)
                VALUES ($version, '[]', NULL);
                """;
            seed.Parameters.AddWithValue("$version", Guid.NewGuid().ToString("N"));
            await seed.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task ExecuteAsync(SqliteConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
