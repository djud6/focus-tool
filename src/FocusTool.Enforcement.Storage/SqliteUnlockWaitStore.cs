using System.Globalization;
using System.Text.Json;
using FocusTool.Core.Storage;

namespace FocusTool.Enforcement.Storage;

public sealed class SqliteUnlockWaitStore : IUnlockWaitStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly EnforcementDatabase _database;

    public SqliteUnlockWaitStore(EnforcementDatabase database) =>
        _database = database ?? throw new ArgumentNullException(nameof(database));

    public async Task<UnlockWaitRecord?> LoadAsync(Guid requestId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT effective_at_local, timer_json FROM unlock_wait WHERE request_id = $id;";
        command.Parameters.AddWithValue("$id", requestId.ToString("D"));

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false)) return null;

        return new UnlockWaitRecord(
            requestId,
            DateTime.ParseExact(reader.GetString(0), "O", CultureInfo.InvariantCulture, DateTimeStyles.None),
            JsonSerializer.Deserialize<WaitTimerRecord>(reader.GetString(1), Json)!);
    }

    public async Task SaveAsync(UnlockWaitRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO unlock_wait (request_id, effective_at_local, timer_json) VALUES ($id, $at, $timer)
            ON CONFLICT (request_id) DO UPDATE SET
                effective_at_local = excluded.effective_at_local,
                timer_json         = excluded.timer_json;
            """;
        command.Parameters.AddWithValue("$id", record.RequestId.ToString("D"));
        command.Parameters.AddWithValue(
            "$at",
            DateTime.SpecifyKind(record.EffectiveAtLocal, DateTimeKind.Unspecified).ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$timer", JsonSerializer.Serialize(record.Timer, Json));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync(Guid requestId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM unlock_wait WHERE request_id = $id;";
        command.Parameters.AddWithValue("$id", requestId.ToString("D"));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
