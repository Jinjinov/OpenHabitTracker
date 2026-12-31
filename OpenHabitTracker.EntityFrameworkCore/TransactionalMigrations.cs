using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;
using System.Data.Common;
using System.Globalization;

namespace OpenHabitTracker.EntityFrameworkCore;

// Runs every pending migration in a transaction of its own, so an app that is killed meanwhile finds the migration either done or not begun.
// EF's own MigrateAsync commits in the middle of a migration that changes a column, because SQLite then needs a new table and switches
// the foreign keys off outside any transaction. Killed after that commit, every later start failed on "duplicate column name".
public static class TransactionalMigrations
{
    public static async Task MigrateInTransactions(this DatabaseFacade database)
    {
        // Without a pending migration nothing is written.
        if (!(await database.GetPendingMigrationsAsync()).Any())
            return;

        IMigrationsAssembly migrations = database.GetService<IMigrationsAssembly>();
        IHistoryRepository history = database.GetService<IHistoryRepository>();
        IMigrationsSqlGenerator sqlGenerator = database.GetService<IMigrationsSqlGenerator>();
        IModelRuntimeInitializer modelInitializer = database.GetService<IModelRuntimeInitializer>();
        IRelationalConnection connection = database.GetService<IRelationalConnection>();

        await database.OpenConnectionAsync();

        // Inside a transaction the switch does nothing, and dropping a table would then delete the rows that refer to it.
        // The connection goes back to the pool, so the switch is put back.
        string foreignKeys = (await Read(database, "PRAGMA foreign_keys")).Single();

        try
        {
            await database.ExecuteSqlRawAsync("PRAGMA foreign_keys = 0");

            while (true)
            {
                await using IDbContextTransaction transaction = await database.BeginTransactionAsync();

                // Read inside the transaction, because a second app window can have run it meanwhile.
                if ((await database.GetPendingMigrationsAsync()).FirstOrDefault() is not string id)
                    break;

                await database.ExecuteSqlRawAsync(history.GetCreateIfNotExistsScript());

                Migration migration = migrations.CreateMigration(migrations.Migrations[id], database.ProviderName!);

                IReadOnlyList<MigrationOperation> operations = await WithoutWhatIsThere(database, migration.UpOperations);

                foreach (MigrationCommand command in sqlGenerator.Generate(operations, modelInitializer.Initialize(migration.TargetModel)))
                {
                    // Only the switches of the foreign keys, which are off already.
                    if (!command.TransactionSuppressed)
                        await command.ExecuteNonQueryAsync(connection);
                }

                await database.ExecuteSqlRawAsync(history.GetInsertScript(new HistoryRow(id, ProductInfo.GetVersion())));

                await transaction.CommitAsync();
            }
        }
        finally
        {
            await database.ExecuteSqlRawAsync(foreignKeys == "0" ? "PRAGMA foreign_keys = 0" : "PRAGMA foreign_keys = 1");

            await database.CloseConnectionAsync();
        }
    }

    // Repairs a database that a version up to 1.2.8 left in the middle of a migration. Its rows are complete in every such state:
    // new columns and indexes can be there already, and so can copies of the tables that were to replace the old ones.
    private static async Task<IReadOnlyList<MigrationOperation>> WithoutWhatIsThere(DatabaseFacade database, IReadOnlyList<MigrationOperation> operations)
    {
        List<string> copies = await Read(database, "SELECT name FROM sqlite_master WHERE type = 'table' AND name LIKE 'ef!_temp!_%' ESCAPE '!'");
        List<string> columns = await Read(database, "SELECT m.name || '.' || c.name FROM sqlite_master m JOIN pragma_table_info(m.name) c WHERE m.type = 'table'");
        List<string> indexes = await Read(database, "SELECT name FROM sqlite_master WHERE type = 'index'");

        IEnumerable<MigrationOperation> drops = copies.Select(copy => new DropTableOperation { Name = copy });

        return drops.Concat(operations.Where(operation => operation switch
        {
            AddColumnOperation add => !columns.Contains($"{add.Table}.{add.Name}"),
            CreateIndexOperation create => !indexes.Contains(create.Name),
            _ => true
        })).ToList();
    }

    // The first column of every row.
    private static async Task<List<string>> Read(DatabaseFacade database, string sql)
    {
        await using DbCommand command = database.GetDbConnection().CreateCommand();

        command.CommandText = sql;
        command.Transaction = database.CurrentTransaction?.GetDbTransaction();

        await using DbDataReader reader = await command.ExecuteReaderAsync();

        List<string> rows = new();

        while (await reader.ReadAsync())
            rows.Add(Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture)!);

        return rows;
    }
}
