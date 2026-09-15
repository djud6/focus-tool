using System.Globalization;
using FocusTool.Time;

namespace FocusTool.Enforcement.Storage;

/// <summary>
/// Persists the furthest-forward instant the clock has ever observed.
/// </summary>
/// <remarks>
/// This one row is what stops a countdown being rewound across a restart. The
/// in-memory anchor is deliberately not persisted, so after a restart time is
/// untrusted until a fresh synchronisation succeeds; this value is the floor that
/// synchronisation has to clear.
/// </remarks>
public sealed class SqliteTimeAnchorStore : ITimeAnchorStore
{
    private readonly EnforcementDatabase _database;

    public SqliteTimeAnchorStore(EnforcementDatabase database) =>
        _database = database ?? throw new ArgumentNullException(nameof(database));

    public async Task<DateTimeOffset?> LoadHighWaterUtcAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT high_water_utc FROM time_anchor WHERE id = 1;";

        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);

        return value is string text
            ? DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
            : null;
    }

    public async Task SaveHighWaterUtcAsync(
        DateTimeOffset highWaterUtc,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();

        // Guarded so the stored value can only ever move forward, even if a caller
        // asks otherwise. The clock already refuses backward readings; this is the
        // same rule expressed a second time at the only place it is written, so a
        // future bug upstream cannot quietly undo it.
        command.CommandText =
            """
            INSERT INTO time_anchor (id, high_water_utc)
            VALUES (1, $value)
            ON CONFLICT (id) DO UPDATE SET high_water_utc = $value
            WHERE excluded.high_water_utc > time_anchor.high_water_utc;
            """;
        command.Parameters.AddWithValue("$value", highWaterUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
