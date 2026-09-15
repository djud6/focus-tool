using System.Globalization;
using FocusTool.Core.Storage;
using Microsoft.Data.Sqlite;

namespace FocusTool.Enforcement.Storage;

/// <summary>
/// Pending unlock requests, stored locally.
/// </summary>
/// <remarks>
/// This is the table the hosted store exists to replace. Everything else here can
/// survive being local, because rewriting it is a visible act that leaves a
/// history. A countdown cannot: it is worth something only if the passage of time
/// cannot be faked, and on a machine its owner administers, it can.
///
/// So treat this implementation as the version that works while the hosted one is
/// being built, not as the finished answer.
/// </remarks>
public sealed class SqliteUnlockRequestStore : IUnlockRequestStore
{
    private readonly EnforcementDatabase _database;

    public SqliteUnlockRequestStore(EnforcementDatabase database) =>
        _database = database ?? throw new ArgumentNullException(nameof(database));

    public async Task<IReadOnlyList<PendingUnlockRequest>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText = SelectColumns + " ORDER BY requested_at_trusted_utc IS NULL, requested_at_trusted_utc;";

        var requests = new List<PendingUnlockRequest>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            requests.Add(Read(reader));
        }

        return requests;
    }

    public async Task<PendingUnlockRequest?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText = SelectColumns + " WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString("N"));

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? Read(reader) : null;
    }

    public async Task SaveAsync(PendingUnlockRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO unlock_request (
                id, proposed_rules_json, base_version, proposal_fingerprint,
                requested_at_trusted_utc, elapsed_seconds, last_credited_trusted_utc)
            VALUES ($id, $rules, $baseVersion, $fingerprint, $requestedAt, $elapsed, $lastCredited)
            ON CONFLICT (id) DO UPDATE SET
                proposed_rules_json       = excluded.proposed_rules_json,
                base_version              = excluded.base_version,
                proposal_fingerprint      = excluded.proposal_fingerprint,
                requested_at_trusted_utc  = excluded.requested_at_trusted_utc,
                elapsed_seconds           = excluded.elapsed_seconds,
                last_credited_trusted_utc = excluded.last_credited_trusted_utc;
            """;

        command.Parameters.AddWithValue("$id", request.Id.ToString("N"));
        command.Parameters.AddWithValue("$rules", RuleSerialization.Serialize(request.ProposedRules));
        command.Parameters.AddWithValue("$baseVersion", request.BaseVersion);
        command.Parameters.AddWithValue("$fingerprint", request.ProposalFingerprint);
        command.Parameters.AddWithValue("$requestedAt", Nullable(request.RequestedAtTrustedUtc));
        command.Parameters.AddWithValue("$elapsed", request.ElapsedSeconds);
        command.Parameters.AddWithValue("$lastCredited", Nullable(request.LastCreditedTrustedUtc));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM unlock_request WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString("N"));

        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0;
    }

    private const string SelectColumns =
        """
        SELECT id, proposed_rules_json, base_version, proposal_fingerprint,
               requested_at_trusted_utc, elapsed_seconds, last_credited_trusted_utc
        FROM unlock_request
        """;

    private static PendingUnlockRequest Read(SqliteDataReader reader) => new(
        Guid.ParseExact(reader.GetString(0), "N"),
        RuleSerialization.Deserialize(reader.GetString(1)),
        reader.GetString(2),
        reader.GetString(3),
        reader.IsDBNull(4) ? null : ParseInstant(reader.GetString(4)),
        reader.GetInt64(5),
        reader.IsDBNull(6) ? null : ParseInstant(reader.GetString(6)));

    private static object Nullable(DateTimeOffset? value) =>
        value.HasValue ? value.Value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture) : DBNull.Value;

    private static DateTimeOffset ParseInstant(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
