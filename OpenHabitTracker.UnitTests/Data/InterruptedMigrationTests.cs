using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NSubstitute;
using OpenHabitTracker.Blazor.Web;
using OpenHabitTracker.Blazor.Web.Data;
using OpenHabitTracker.Data;
using System.Data.Common;
using LocalDataAccess = OpenHabitTracker.EntityFrameworkCore.DataAccess;
using LocalDbContext = OpenHabitTracker.EntityFrameworkCore.ApplicationDbContext;
using ServerDbContext = OpenHabitTracker.Blazor.Web.Data.ApplicationDbContext;

namespace OpenHabitTracker.UnitTests.Data;

// The store opened after an app was killed during a migration, by this version or by one that used EF's MigrateAsync.
// What EF's MigrateAsync makes of an untouched database is the expected result everywhere.
[Parallelizable(ParallelScope.All)]
public abstract class InterruptedMigrationTests<TContext> where TContext : DbContext
{
    // The last migration of the version before the one that changes the type of columns, which SQLite does by replacing the table.
    protected abstract string BeforeTheTablesAreReplaced { get; }

    protected abstract TContext CreateContext(DbContextOptions<TContext> options);

    protected abstract IDataAccess CreateDataAccess(Func<TContext> createContext);

    // Lets the first steps through and fails every one after them, as if the process was gone.
    private sealed class Interruption(int steps) : DbCommandInterceptor, IDbTransactionInterceptor
    {
        public int Steps { get; private set; }

        public int Transactions { get; private set; }

        public bool Happened => Steps > steps;

        private void Step()
        {
            if (++Steps > steps)
                throw new OperationCanceledException("killed");
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Step();

            return ValueTask.FromResult(result);
        }

        public override ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            Step();

            return ValueTask.FromResult(result);
        }

        public ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(DbConnection connection, TransactionStartingEventData eventData, InterceptionResult<DbTransaction> result, CancellationToken cancellationToken = default)
        {
            Transactions++;

            return ValueTask.FromResult(result);
        }

        public ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction, TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            Step();

            return ValueTask.FromResult(result);
        }

        public Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            Step();

            return Task.CompletedTask;
        }
    }

    private sealed class ForeignKeysAtADrop : DbCommandInterceptor
    {
        public List<object?> ForeignKeys { get; } = new();

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("DROP TABLE"))
            {
                using DbCommand read = command.Connection!.CreateCommand();
                read.CommandText = "PRAGMA foreign_keys";
                read.Transaction = command.Transaction;

                ForeignKeys.Add(read.ExecuteScalar());
            }

            return ValueTask.FromResult(result);
        }
    }

    private static SqliteConnection Open(string dataSource = ":memory:")
    {
        SqliteConnection connection = new($"DataSource={dataSource}");
        connection.Open();

        return connection;
    }

    // What the next start of the app finds: the committed content, on a connection of its own.
    private static SqliteConnection Copy(SqliteConnection source)
    {
        SqliteConnection copy = Open();
        source.BackupDatabase(copy);

        return copy;
    }

    private TContext Context(SqliteConnection connection, IInterceptor? interceptor = null)
    {
        DbContextOptionsBuilder<TContext> builder = new DbContextOptionsBuilder<TContext>().UseSqlite(connection);

        if (interceptor is not null)
            builder.AddInterceptors(interceptor);

        return CreateContext(builder.Options);
    }

    // With a limit, because EF waits forever for the lock of a killed process.
    private Task Start(SqliteConnection connection, IInterceptor? interceptor = null) =>
        CreateDataAccess(() => Context(connection, interceptor)).Initialize().WaitAsync(TimeSpan.FromSeconds(30));

    private async Task MigrateWithEf(SqliteConnection connection, string? migration = null, IInterceptor? interceptor = null)
    {
        using TContext context = Context(connection, interceptor);

        await context.GetService<IMigrator>().MigrateAsync(migration);
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static List<string> Read(SqliteConnection connection, string sql)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;

        using SqliteDataReader reader = command.ExecuteReader();

        List<string> rows = new();

        while (reader.Read())
            rows.Add(string.Join("|", Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "NULL" : $"{reader.GetDataTypeName(i)} {reader.GetValue(i)}")));

        return rows;
    }

    private static List<string> Tables(SqliteConnection connection)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name <> '__EFMigrationsLock' ORDER BY name";

        using SqliteDataReader reader = command.ExecuteReader();

        List<string> tables = new();

        while (reader.Read())
            tables.Add(reader.GetString(0));

        return tables;
    }

    // Every table, index and row. The table of EF's own lock is left out, since only MigrateAsync makes one.
    private static List<string> Dump(SqliteConnection connection)
    {
        List<string> dump = Read(connection, "SELECT type, name, tbl_name, sql FROM sqlite_master WHERE tbl_name <> '__EFMigrationsLock' ORDER BY type, name");

        foreach (string table in Tables(connection))
            dump.AddRange(Read(connection, $"SELECT * FROM \"{table}\" ORDER BY 1, 2").Select(row => $"{table}: {row}"));

        dump.AddRange(Read(connection, "PRAGMA foreign_key_check"));
        dump.AddRange(Read(connection, "PRAGMA integrity_check"));

        return dump;
    }

    // Two rows in every table, the first of each table referring to the first of the others and the second to the second.
    private static void FillEveryTable(SqliteConnection connection)
    {
        Execute(connection, "PRAGMA foreign_keys = 0");

        foreach (string table in Tables(connection).Where(x => !x.StartsWith("__EF") && !x.StartsWith("sqlite_")))
        {
            List<(string Name, string Type)> columns = new();

            using (SqliteCommand command = connection.CreateCommand())
            {
                command.CommandText = $"SELECT name, type FROM pragma_table_info('{table}')";

                using SqliteDataReader reader = command.ExecuteReader();

                while (reader.Read())
                    columns.Add((reader.GetString(0), reader.GetString(1)));
            }

            foreach (int row in new[] { 1, 2 })
            {
                IEnumerable<string> values = columns.Select(x => x.Type == "TEXT" ? $"'{table}.{x.Name}.{row}'" : row.ToString());

                Execute(connection, $"INSERT OR REPLACE INTO \"{table}\" ({string.Join(", ", columns.Select(x => $"\"{x.Name}\""))}) VALUES ({string.Join(", ", values)})");
            }
        }

        Execute(connection, "PRAGMA foreign_keys = 1");
    }

    // The empty string stands for a database without a single table.
    private async Task<SqliteConnection> CreateAt(string migration)
    {
        SqliteConnection connection = Open();

        if (migration.Length > 0)
        {
            await MigrateWithEf(connection, migration);

            FillEveryTable(connection);
        }

        return connection;
    }

    private async Task<List<string>> MigratedByEf(SqliteConnection start)
    {
        using SqliteConnection connection = Copy(start);

        await MigrateWithEf(connection);

        return Dump(connection);
    }

    private List<string> Migrations()
    {
        using SqliteConnection connection = Open();
        using TContext context = Context(connection);

        return context.Database.GetMigrations().ToList();
    }

    [Test]
    public async Task Initialize_FromEveryEarlierVersion_EndsAsWithEf()
    {
        foreach (string migration in Migrations().Prepend(""))
        {
            using SqliteConnection connection = await CreateAt(migration);

            List<string> expected = await MigratedByEf(connection);

            await Start(connection);

            Assert.That(Dump(connection), Is.EqualTo(expected), $"from '{migration}'");
        }
    }

    // Also the update after the first install, so that both a first start and an update are covered.
    [TestCase(false)]
    [TestCase(true)]
    public async Task Initialize_KilledAtAnyStep_TheNextStartCompletes(bool update)
    {
        using SqliteConnection start = await CreateAt(update ? BeforeTheTablesAreReplaced : "");

        List<string> expected = await MigratedByEf(start);

        int killed = 0;

        for (int step = 0; ; step++)
        {
            using SqliteConnection connection = Copy(start);

            Interruption interruption = new(step);

            try
            {
                await Start(connection, interruption);
            }
            catch (OperationCanceledException)
            {
            }

            if (!interruption.Happened)
                break;

            killed++;

            using SqliteConnection next = Copy(connection);

            // Between two starts there is never half of a migration.
            Assert.That(Read(next, "SELECT name FROM sqlite_master WHERE name LIKE 'ef!_temp!_%' ESCAPE '!'"), Is.Empty, $"killed at step {step}");

            await Start(next);

            Assert.That(Dump(next), Is.EqualTo(expected), $"killed at step {step}");
        }

        Assert.That(killed, Is.GreaterThan(20));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Initialize_AfterAVersionWithEfsMigrateWasKilledAtAnyStep_RepairsTheDatabase(bool update)
    {
        using SqliteConnection start = await CreateAt(update ? BeforeTheTablesAreReplaced : "");

        List<string> expected = await MigratedByEf(start);

        int broken = 0;

        for (int step = 0; ; step++)
        {
            using SqliteConnection connection = Copy(start);

            Interruption interruption = new(step);

            try
            {
                await MigrateWithEf(connection, interceptor: interruption);
            }
            catch (OperationCanceledException)
            {
            }

            if (!interruption.Happened)
                break;

            // One broken database is enough to know that there was something to repair.
            if (broken == 0)
            {
                using SqliteConnection again = Copy(connection);

                // The lock that the killed process still held.
                if (Read(again, "SELECT name FROM sqlite_master WHERE name = '__EFMigrationsLock'").Count > 0)
                    Execute(again, "DELETE FROM \"__EFMigrationsLock\"");

                try
                {
                    await MigrateWithEf(again);
                }
                catch (SqliteException)
                {
                    broken++;
                }
            }

            using SqliteConnection next = Copy(connection);

            await Start(next);

            Assert.That(Dump(next), Is.EqualTo(expected), $"killed at step {step}");
        }

        Assert.That(broken, Is.GreaterThan(0), "no step left a database that EF cannot open, so nothing was repaired");
    }

    [Test]
    public async Task Initialize_NothingToMigrate_WritesNothing()
    {
        using SqliteConnection connection = await CreateAt("");
        await Start(connection);

        List<string> before = Read(connection, "SELECT total_changes(), (SELECT schema_version FROM pragma_schema_version)");

        Interruption counter = new(int.MaxValue);
        await Start(connection, counter);

        Assert.Multiple(() =>
        {
            Assert.That(counter.Transactions, Is.Zero);
            Assert.That(counter.Steps, Is.Zero);
            Assert.That(Read(connection, "SELECT total_changes(), (SELECT schema_version FROM pragma_schema_version)"), Is.EqualTo(before));
        });
    }

    [Test]
    public async Task Initialize_AMigrationFails_ReportsItAndLeavesTheDatabaseAsItWas()
    {
        using SqliteConnection connection = await CreateAt(BeforeTheTablesAreReplaced);

        // The migration adds a column to it, after it has changed other tables.
        Execute(connection, "DROP TABLE \"Times\"");

        List<string> before = Dump(connection);

        SqliteException? exception = await Assert.ThrowsAsync<SqliteException>(() => Start(connection));

        Assert.Multiple(() =>
        {
            Assert.That(exception!.Message, Does.Contain("Times"));
            Assert.That(Dump(connection), Is.EqualTo(before));
            Assert.That(Read(connection, "PRAGMA foreign_keys"), Is.EqualTo(new[] { "INTEGER 1" }));
        });
    }

    [TestCase(0)]
    [TestCase(1)]
    public async Task Initialize_AfterMigrating_ForeignKeysAreAsBefore(int foreignKeys)
    {
        using SqliteConnection connection = await CreateAt("");
        Execute(connection, $"PRAGMA foreign_keys = {foreignKeys}");

        await Start(connection);

        Assert.That(Read(connection, "PRAGMA foreign_keys"), Is.EqualTo(new[] { $"INTEGER {foreignKeys}" }));
    }

    // Replacing a table drops the old one, which would delete every row that refers to it.
    [Test]
    public async Task Initialize_WhileATableIsReplaced_ForeignKeysAreOff()
    {
        using SqliteConnection connection = await CreateAt(BeforeTheTablesAreReplaced);

        ForeignKeysAtADrop drops = new();

        await Start(connection, drops);

        Assert.That(drops.ForeignKeys, Is.Not.Empty.And.All.EqualTo(0L));
    }

    [Test]
    public async Task Initialize_TwoProcessesAtTheSameTime_BothSucceedAndMigrateOnce()
    {
        List<string> expected;

        using (SqliteConnection empty = Open())
            expected = await MigratedByEf(empty);

        for (int round = 0; round < 5; round++)
        {
            string path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.db");

            try
            {
                using (SqliteConnection first = Open($"{path};Pooling=False"))
                using (SqliteConnection second = Open($"{path};Pooling=False"))
                {
                    await Task.WhenAll(Task.Run(() => Start(first)), Task.Run(() => Start(second)));

                    Assert.That(Dump(first), Is.EqualTo(expected));
                }
            }
            finally
            {
                File.Delete(path);
            }
        }
    }

    // EF's MigrateAsync refuses to run when a changed entity has no migration. The store does not call it.
    [Test]
    public void Model_HasAMigrationForEveryChange()
    {
        using SqliteConnection connection = Open();
        using TContext context = Context(connection);

        Assert.That(context.Database.HasPendingModelChanges(), Is.False);
    }
}

[TestFixture]
public class LocalInterruptedMigrationTests : InterruptedMigrationTests<LocalDbContext>
{
    protected override string BeforeTheTablesAreReplaced => "20260910171036_AddAdditionalSettings";

    protected override LocalDbContext CreateContext(DbContextOptions<LocalDbContext> options) => new(options);

    private sealed class ContextFactory(Func<LocalDbContext> createContext) : IDbContextFactory<LocalDbContext>
    {
        public LocalDbContext CreateDbContext() => createContext();
    }

    protected override IDataAccess CreateDataAccess(Func<LocalDbContext> createContext) => new LocalDataAccess(new ContextFactory(createContext));
}

[TestFixture]
public class ServerInterruptedMigrationTests : InterruptedMigrationTests<ServerDbContext>
{
    protected override string BeforeTheTablesAreReplaced => "20260910171022_AddAdditionalSettingsAndTokenReuse";

    protected override ServerDbContext CreateContext(DbContextOptions<ServerDbContext> options) => new(options);

    private sealed class ContextFactory(Func<ServerDbContext> createContext) : IDbContextFactory<ServerDbContext>
    {
        public ServerDbContext CreateDbContext() => createContext();
    }

    protected override IDataAccess CreateDataAccess(Func<ServerDbContext> createContext)
    {
        UserManager<ApplicationUser> userManager = Substitute.For<UserManager<ApplicationUser>>(
            Substitute.For<IUserStore<ApplicationUser>>(), null!, null!, null!, null!, null!, null!, null!, null!);

        return new ApplicationDataAccess(new ContextFactory(createContext), userManager, Substitute.For<ICurrentUser>());
    }
}
