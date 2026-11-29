using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Npgsql;

namespace UniversityRecords.Data;

public static class DatabaseOptions
{
    public static string Connection(IConfiguration config, bool migrator)
    {
        var password = config[migrator ? "URS_MIGRATION_PASSWORD" : "URS_RUNTIME_PASSWORD"];
        if (string.IsNullOrWhiteSpace(password))
            throw new InvalidOperationException("Set the database password for the selected operation.");

        return new NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1",
            Port = config.GetValue("URS_DB_PORT", 15432),
            Database = "university_records",
            Username = migrator ? "urs_migrator" : "urs_runtime",
            Password = password,
            SearchPath = "urs,pg_catalog",
            Timeout = 5
        }.ConnectionString;
    }

    public static void Configure(DbContextOptionsBuilder builder, string connection) =>
        builder.UseNpgsql(connection, npgsql =>
            npgsql.MigrationsHistoryTable("__ef_migrations_history", RecordsDb.Schema));
}

public sealed class RecordsDesignFactory : IDesignTimeDbContextFactory<RecordsDb>
{
    public RecordsDb CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<RecordsDb>();
        DatabaseOptions.Configure(options, "Host=127.0.0.1;Database=university_records;Username=urs_migrator");
        return new RecordsDb(options.Options);
    }
}
