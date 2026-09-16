using System.Globalization;
using FocusTool.Core.Storage;

namespace FocusTool.Enforcement.Storage;

/// <summary>
/// Stores the commitment code's hash and the current edit window.
/// </summary>
/// <remarks>
/// A single row. The code itself is never here in any recoverable form, and there
/// is no code path in this project that could write one, because nothing outside
/// the hashing function ever sees it.
/// </remarks>
public sealed class SqliteLockStore : ILockStore
{
    private readonly EnforcementDatabase _database;

    public SqliteLockStore(EnforcementDatabase database) =>
        _database = database ?? throw new ArgumentNullException(nameof(database));

    public async Task<LockState> LoadAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT hash, salt, iterations, edit_window_closes_at FROM commitment_lock WHERE id = 1;";

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return LockState.Unset;
        }

        return new LockState(
            reader.IsDBNull(0) ? null : (byte[])reader[0],
            reader.IsDBNull(1) ? null : (byte[])reader[1],
            reader.IsDBNull(2) ? 0 : reader.GetInt32(2),
            reader.IsDBNull(3)
                ? null
                : DateTimeOffset.Parse(reader.GetString(3), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));
    }

    public async Task SaveAsync(LockState state, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(state);

        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO commitment_lock (id, hash, salt, iterations, edit_window_closes_at)
            VALUES (1, $hash, $salt, $iterations, $closesAt)
            ON CONFLICT (id) DO UPDATE SET
                hash                  = excluded.hash,
                salt                  = excluded.salt,
                iterations            = excluded.iterations,
                edit_window_closes_at = excluded.edit_window_closes_at;
            """;

        command.Parameters.AddWithValue("$hash", (object?)state.Hash ?? DBNull.Value);
        command.Parameters.AddWithValue("$salt", (object?)state.Salt ?? DBNull.Value);
        command.Parameters.AddWithValue("$iterations", state.Iterations);
        command.Parameters.AddWithValue(
            "$closesAt",
            state.EditWindowClosesAtTrustedUtc is { } closesAt
                ? closesAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)
                : DBNull.Value);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
