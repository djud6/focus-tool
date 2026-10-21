using System.Text.Json;
using FocusTool.Core.Storage;

namespace FocusTool.Enforcement.Storage;

/// <summary>
/// Break state as one JSON document in one row.
/// </summary>
/// <remarks>
/// One document rather than tables because it is small, always read and written
/// whole, and changes shape as breaks grow features; a row per field would turn
/// every one of those into a migration.
/// </remarks>
public sealed class SqliteBreakStore : IBreakStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly EnforcementDatabase _database;

    public SqliteBreakStore(EnforcementDatabase database) =>
        _database = database ?? throw new ArgumentNullException(nameof(database));

    public async Task<BreakRecord?> LoadAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT state_json FROM break_state WHERE id = 1;";

        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is string json
            ? JsonSerializer.Deserialize<BreakRecord>(json, Json)
            : null;
    }

    public async Task SaveAsync(BreakRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);

        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO break_state (id, state_json) VALUES (1, $json)
            ON CONFLICT (id) DO UPDATE SET state_json = excluded.state_json;
            """;
        command.Parameters.AddWithValue("$json", JsonSerializer.Serialize(record, Json));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
