using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TT_Website.Data;

namespace TT_Website.Services;

public static class DatabaseMaintenance
{
    public static void RequireKnownSchema(AppDbContext database)
    {
        var known = database.Database.GetMigrations().ToHashSet(StringComparer.Ordinal);
        if (database.Database.GetAppliedMigrations().Any(migration => !known.Contains(migration)))
            throw new InvalidOperationException("Das Datenbankschema ist neuer als dieses Release. Kein automatisches Schema-Rollback.");
    }

    public static void RequireCurrentSchema(AppDbContext database)
    {
        RequireKnownSchema(database);
        if (database.Database.GetPendingMigrations().Any())
            throw new InvalidOperationException("Datenbankmigration erforderlich; kontrollierte Migration mit Backup ausführen.");
    }

    public static void Verify(string connectionString)
    {
        using var connection = new SqliteConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA cipher_version;";
        if (string.IsNullOrWhiteSpace(command.ExecuteScalar()?.ToString())) throw new InvalidOperationException("SQLCipher ist nicht verfügbar.");
        command.CommandText = "PRAGMA integrity_check;";
        if (!Equals(command.ExecuteScalar(), "ok")) throw new InvalidOperationException("Datenbankintegrität fehlgeschlagen.");
    }

    public static void Backup(string connectionString, string destination)
    {
        destination = Path.GetFullPath(destination);
        if (File.Exists(destination)) throw new IOException("Das Backupziel existiert bereits.");
        var target = new SqliteConnectionStringBuilder(connectionString) { DataSource = destination, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false };
        var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        target.DataSource = temporary;
        try
        {
            using (var source = new SqliteConnection(connectionString))
            using (var output = new SqliteConnection(target.ToString()))
            {
                source.Open(); output.Open(); source.BackupDatabase(output);
            }
            Verify(target.ToString());
            File.Move(temporary, destination);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    public static bool Run(string[] args, IConfiguration configuration, string root, string connectionString)
    {
        var commands = new[] { "--check-database", "--check-schema", "--backup-database", "--migrate-database" };
        if (!commands.Any(args.Contains)) return false;
        if (commands.Count(args.Contains) != 1) throw new InvalidOperationException("Genau einen Wartungsbefehl angeben.");
        Verify(connectionString);
        using var database = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connectionString).Options);
        if (args.Contains("--backup-database"))
            Backup(connectionString, configuration["backup-database"] ?? throw new InvalidOperationException("Backupziel fehlt."));
        if (args.Contains("--migrate-database"))
        {
            RequireKnownSchema(database);
            // The configuration provider can consume --backup-directory as the value
            // of the preceding standalone --migrate-database flag used by activate.sh.
            var index = Array.IndexOf(args, "--backup-directory");
            var directory = index >= 0 ? args.ElementAtOrDefault(index + 1) : configuration["backup-directory"];
            if (string.IsNullOrWhiteSpace(directory) || directory.StartsWith("--", StringComparison.Ordinal))
                throw new InvalidOperationException("Migration erfordert --backup-directory.");
            Directory.CreateDirectory(directory);
            Backup(connectionString, Path.Combine(directory, "before-migration-" + DateTime.UtcNow.ToString("yyyyMMddTHHmmss") + "-" + Guid.NewGuid().ToString("N") + ".db"));
            database.Database.Migrate();
            Verify(connectionString);
        }
        if (args.Contains("--check-schema")) RequireCurrentSchema(database);
        Console.WriteLine("Datenbankprüfung/Wartung erfolgreich (SQLCipher).");
        return true;
    }
}
