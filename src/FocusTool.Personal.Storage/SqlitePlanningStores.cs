using System.Globalization;
using Microsoft.Data.Sqlite;

namespace FocusTool.Personal.Storage;

internal static class PlanningValues
{
    public const string TimeFormat = "HH:mm";

    public static string Write(TimeOnly time) => time.ToString(TimeFormat, CultureInfo.InvariantCulture);

    public static TimeOnly ReadTime(SqliteDataReader reader, int ordinal) =>
        TimeOnly.ParseExact(reader.GetString(ordinal), TimeFormat, CultureInfo.InvariantCulture);
}

public sealed class SqliteRecurringEventStore : IRecurringEventStore
{
    private readonly PersonalDatabase _database;

    public SqliteRecurringEventStore(PersonalDatabase database) =>
        _database = database ?? throw new ArgumentNullException(nameof(database));

    public async Task<IReadOnlyList<RecurringEvent>> AllAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT id, title, day_of_week, start_time, end_time, notes FROM recurring_event ORDER BY day_of_week, start_time;";

        var events = new List<RecurringEvent>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            events.Add(new RecurringEvent(
                Guid.ParseExact(reader.GetString(0), "N"),
                reader.GetString(1),
                (DayOfWeek)reader.GetInt32(2),
                PlanningValues.ReadTime(reader, 3),
                PlanningValues.ReadTime(reader, 4),
                SqlValues.ReadString(reader, 5)));
        }

        return events;
    }

    public async Task SaveAsync(RecurringEvent recurringEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(recurringEvent);

        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            INSERT INTO recurring_event (id, title, day_of_week, start_time, end_time, notes)
            VALUES ($id, $title, $day, $start, $end, $notes)
            ON CONFLICT (id) DO UPDATE SET
                title       = excluded.title,
                day_of_week = excluded.day_of_week,
                start_time  = excluded.start_time,
                end_time    = excluded.end_time,
                notes       = excluded.notes;
            """;

        command.Parameters.AddWithValue("$id", recurringEvent.Id.ToString("N"));
        command.Parameters.AddWithValue("$title", recurringEvent.Title);
        command.Parameters.AddWithValue("$day", (int)recurringEvent.Day);
        command.Parameters.AddWithValue("$start", PlanningValues.Write(recurringEvent.Start));
        command.Parameters.AddWithValue("$end", PlanningValues.Write(recurringEvent.End));
        command.Parameters.AddWithValue("$notes", SqlValues.Nullable(recurringEvent.Notes));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM recurring_event WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString("N"));

        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0;
    }
}

public sealed class SqlitePlanStore : IPlanStore
{
    private readonly PersonalDatabase _database;

    public SqlitePlanStore(PersonalDatabase database) =>
        _database = database ?? throw new ArgumentNullException(nameof(database));

    public async Task<IReadOnlyList<PlanBlock>> ForDateAsync(DateOnly date, CancellationToken cancellationToken = default)
    {
        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT start_time, end_time, kind, title, task_id FROM plan_block WHERE date = $date ORDER BY position;";
        command.Parameters.AddWithValue("$date", date.ToString(SqlValues.DateFormat));

        var blocks = new List<PlanBlock>();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            blocks.Add(new PlanBlock(
                PlanningValues.ReadTime(reader, 0),
                PlanningValues.ReadTime(reader, 1),
                Enum.Parse<PlanBlockKind>(reader.GetString(2)),
                reader.GetString(3),
                SqlValues.ReadGuid(reader, 4)));
        }

        return blocks;
    }

    public async Task SaveAsync(DateOnly date, IReadOnlyList<PlanBlock> blocks, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(blocks);

        await using var connection = await _database.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await using (var clear = connection.CreateCommand())
        {
            clear.Transaction = transaction;
            clear.CommandText = "DELETE FROM plan_block WHERE date = $date;";
            clear.Parameters.AddWithValue("$date", date.ToString(SqlValues.DateFormat));
            await clear.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        for (var i = 0; i < blocks.Count; i++)
        {
            var block = blocks[i];

            await using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText =
                """
                INSERT INTO plan_block (date, position, start_time, end_time, kind, title, task_id)
                VALUES ($date, $position, $start, $end, $kind, $title, $taskId);
                """;
            insert.Parameters.AddWithValue("$date", date.ToString(SqlValues.DateFormat));
            insert.Parameters.AddWithValue("$position", i);
            insert.Parameters.AddWithValue("$start", PlanningValues.Write(block.Start));
            insert.Parameters.AddWithValue("$end", PlanningValues.Write(block.End));
            insert.Parameters.AddWithValue("$kind", block.Kind.ToString());
            insert.Parameters.AddWithValue("$title", block.Title);
            insert.Parameters.AddWithValue("$taskId", SqlValues.Nullable(block.TaskId));
            await insert.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }
}
