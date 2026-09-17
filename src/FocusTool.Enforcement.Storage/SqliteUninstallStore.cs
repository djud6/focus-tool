using System.Globalization;
using FocusTool.Core.Storage;

namespace FocusTool.Enforcement.Storage;

/// <summary>Stores the single pending uninstall request, if there is one.</summary>
public sealed class SqliteUninstallStore : IUninstallStore
{
    private readonly EnforcementDatabase _database;

    public SqliteUninstallStore(EnforcementDatabase database) =>
        _database = database ?? throw new ArgumentNullException(nameof(database));

    public async Task<UninstallRecord?> LoadAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT request_id, requested_at_trusted_utc, elapsed_ticks, last_monotonic_ticks,
                   last_trusted_utc, elapsed_ticks_at_last_trusted
            FROM uninstall_request WHERE id = 1;
            """;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) return null;

        return new UninstallRecord(
            Guid.Parse(reader.GetString(0)),
            ReadInstant(reader, 1),
            reader.GetInt64(2),
            reader.GetInt64(3),
            ReadInstant(reader, 4),
            reader.GetInt64(5));
    }

    public async Task SaveAsync(UninstallRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO uninstall_request (id, request_id, requested_at_trusted_utc, elapsed_ticks,
                                           last_monotonic_ticks, last_trusted_utc, elapsed_ticks_at_last_trusted)
            VALUES (1, $id, $requested, $elapsed, $monotonic, $trusted, $elapsedAtTrusted)
            ON CONFLICT (id) DO UPDATE SET
                request_id                    = excluded.request_id,
                requested_at_trusted_utc      = excluded.requested_at_trusted_utc,
                elapsed_ticks                 = excluded.elapsed_ticks,
                last_monotonic_ticks          = excluded.last_monotonic_ticks,
                last_trusted_utc              = excluded.last_trusted_utc,
                elapsed_ticks_at_last_trusted = excluded.elapsed_ticks_at_last_trusted;
            """;

        command.Parameters.AddWithValue("$id", record.Id.ToString("D"));
        command.Parameters.AddWithValue("$requested", WriteInstant(record.RequestedAtTrustedUtc));
        command.Parameters.AddWithValue("$elapsed", record.ElapsedTicks);
        command.Parameters.AddWithValue("$monotonic", record.LastMonotonicTicks);
        command.Parameters.AddWithValue("$trusted", WriteInstant(record.LastTrustedUtc));
        command.Parameters.AddWithValue("$elapsedAtTrusted", record.ElapsedTicksAtLastTrusted);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM uninstall_request;";
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static DateTimeOffset? ReadInstant(Microsoft.Data.Sqlite.SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal)
            ? null
            : DateTimeOffset.Parse(reader.GetString(ordinal), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private static object WriteInstant(DateTimeOffset? value) =>
        value is { } instant ? instant.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture) : DBNull.Value;
}
