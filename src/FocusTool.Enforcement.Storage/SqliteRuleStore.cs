using System.Globalization;
using FocusTool.Core.Rules;
using FocusTool.Core.Storage;
using FocusTool.Time;
using Microsoft.Data.Sqlite;

namespace FocusTool.Enforcement.Storage;

/// <summary>
/// Stores rules locally, as append-only revisions.
/// </summary>
/// <remarks>
/// <b>What this protects against, stated plainly.</b>
///
/// Not an administrator. This file can be edited, replaced, or deleted by anyone
/// with the rights this machine's owner already has, and encrypting or signing it
/// would be obfuscation, because the key has to be openable by the same machine.
/// Pretending otherwise anywhere in this code would be worse than useless.
///
/// What it does do is make a change deliberate rather than accidental, survive a
/// crash without losing the previous state, and leave a history rather than a
/// single mutable row. The thing that actually makes the wait unforgeable is
/// keeping the pending request timestamps off this machine entirely, which is the
/// hosted store that implements this same interface.
/// </remarks>
public sealed class SqliteRuleStore : IRuleStore
{
    private readonly EnforcementDatabase _database;
    private readonly ITrustedClock _clock;

    public SqliteRuleStore(EnforcementDatabase database, ITrustedClock clock)
    {
        _database = database ?? throw new ArgumentNullException(nameof(database));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public async Task<RuleSetSnapshot> LoadAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        var latest = await ReadLatestAsync(connection, cancellationToken).ConfigureAwait(false);

        return latest ?? throw new InvalidOperationException(
            "The rule store has no revisions. Call InitialiseAsync on the database before using it.");
    }

    public async Task<RuleSetSnapshot> SaveAsync(
        RuleSet rules,
        string expectedVersion,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentException.ThrowIfNullOrWhiteSpace(expectedVersion);

        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        // Immediate rather than deferred, so the write lock is taken before the
        // version is read. A deferred transaction would let two writers both read
        // the same version and both believe they won.
        await using var transaction = (SqliteTransaction)await connection
            .BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken)
            .ConfigureAwait(false);

        var current = await ReadLatestAsync(connection, cancellationToken, transaction).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The rule store has no revisions.");

        if (!string.Equals(current.Version, expectedVersion, StringComparison.Ordinal))
        {
            throw new ConcurrentRuleModificationException(expectedVersion, current.Version);
        }

        var version = Guid.NewGuid().ToString("N");

        // Null when time is untrusted. Falling back to the system clock would put a
        // number here that looks like evidence and is not.
        var savedAt = _clock.TryGetNowUtc();

        await using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText =
                """
                INSERT INTO rule_set_revision (version, rules_json, saved_at_utc)
                VALUES ($version, $rules, $savedAt);
                """;
            insert.Parameters.AddWithValue("$version", version);
            insert.Parameters.AddWithValue("$rules", RuleSerialization.Serialize(rules));
            insert.Parameters.AddWithValue(
                "$savedAt",
                savedAt.HasValue ? savedAt.Value.ToString("O", CultureInfo.InvariantCulture) : DBNull.Value);

            await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return new RuleSetSnapshot(rules, version, savedAt);
    }

    /// <summary>Every revision, newest first. The raw material for the audit trail.</summary>
    public async Task<IReadOnlyList<RuleSetSnapshot>> HistoryAsync(
        int limit = 50,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT version, rules_json, saved_at_utc
            FROM rule_set_revision
            ORDER BY seq DESC
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$limit", limit);

        var snapshots = new List<RuleSetSnapshot>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            snapshots.Add(Read(reader));
        }

        return snapshots;
    }

    private static async Task<RuleSetSnapshot?> ReadLatestAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken,
        SqliteTransaction? transaction = null)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            SELECT version, rules_json, saved_at_utc
            FROM rule_set_revision
            ORDER BY seq DESC
            LIMIT 1;
            """;

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? Read(reader) : null;
    }

    private static RuleSetSnapshot Read(SqliteDataReader reader)
    {
        var version = reader.GetString(0);
        var rules = RuleSerialization.Deserialize(reader.GetString(1));

        DateTimeOffset? savedAt = reader.IsDBNull(2)
            ? null
            : DateTimeOffset.Parse(reader.GetString(2), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

        return new RuleSetSnapshot(rules, version, savedAt);
    }
}
