using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace UniversityRecords.Data;

public static class DatabaseInitializer
{
    internal static PasswordHasher<Account> PasswordHasher() =>
        new(Microsoft.Extensions.Options.Options.Create(new PasswordHasherOptions
        {
            IterationCount = 210_000
        }));

    public static async Task InitializeAsync(IConfiguration config)
    {
        var password = config["URS_DEMO_PASSWORD"];
        if (string.IsNullOrWhiteSpace(password) || password.Length < 12 || password.Length > 256)
            throw new InvalidOperationException("Set a local demo password with 12 to 256 characters.");

        var connectionString = DatabaseOptions.Connection(config, migrator: true);
        var options = new DbContextOptionsBuilder<RecordsDb>();
        DatabaseOptions.Configure(options, connectionString);
        await using var database = new RecordsDb(options.Options);
        await database.Database.MigrateAsync();

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var guard = new NpgsqlCommand("SELECT pg_advisory_xact_lock(872691)", connection, transaction);
        await guard.ExecuteNonQueryAsync();

        await using var existing = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM urs.policy_guard WHERE id = 1)", connection, transaction);
        if (await existing.ExecuteScalarAsync() is false)
        {
            var sql = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "database", "seed-data.sql"));
            await using var seed = new NpgsqlCommand(sql, connection, transaction);
            var hasher = PasswordHasher();
            foreach (var username in new[]
            {
                "studenta", "studentb", "lecturera", "lecturerb", "registrar", "auditor", "admina", "adminb", "disabled", "multi",
                "demo-student-a02", "demo-student-a03", "demo-student-a04",
                "demo-student-b02", "demo-student-b03", "demo-student-b04",
                "demo-student-a05", "demo-student-a06", "demo-student-b05", "demo-student-b06",
                "demo-student-c01", "demo-student-c02"
            })
            {
                var subject = new Account { Username = username, PasswordHash = "" };
                seed.Parameters.AddWithValue(username.Replace('-', '_') + "_hash", hasher.HashPassword(subject, password));
            }
            await seed.ExecuteNonQueryAsync();
        }

        var grants = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "database", "grants.sql"));
        await using var grantCommand = new NpgsqlCommand(grants, connection, transaction);
        await grantCommand.ExecuteNonQueryAsync();
        await transaction.CommitAsync();
        Console.WriteLine("PostgreSQL migration, synthetic seed and runtime grants verified for setup.");
    }
}
