using Microsoft.Data.Sqlite;

namespace TT_Website.Services;

public static class DatabaseSecurity
{
    private static string KeyPath(IConfiguration configuration, string root) =>
        Path.GetFullPath(configuration["DatabaseSecurity:KeyFile"] ?? ".secrets/database.key", root);

    public static string GetConnectionString(IConfiguration configuration, string root, bool requireExisting = true)
    {
        var key = configuration["DatabaseSecurity:Key"];
        if (string.IsNullOrWhiteSpace(key))
        {
            var path = KeyPath(configuration, root);
            EnsureOutsideWebRoot(root, path, configuration);
            if (!File.Exists(path))
                throw new InvalidOperationException("Datenbankschlüssel fehlt. DatabaseSecurity__Key oder DatabaseSecurity__KeyFile konfigurieren. Siehe SERVERBEREITSTELLUNG.md.");
            key = File.ReadAllText(path).Trim();
        }
        if (key.Length < 32) throw new InvalidOperationException("Datenbankschlüssel muss mindestens 32 Zeichen lang sein.");
        var settings = new SqliteConnectionStringBuilder(configuration.GetConnectionString("DefaultConnection"))
        {
            Password = key
        };
        if (string.IsNullOrWhiteSpace(settings.DataSource))
            throw new InvalidOperationException("Datenbankpfad fehlt.");
        settings.DataSource = Path.GetFullPath(settings.DataSource, root);
        EnsureOutsideWebRoot(root, settings.DataSource, configuration);
        if (requireExisting)
        {
            if (!File.Exists(settings.DataSource)) throw new FileNotFoundException("Die verschlüsselte Datenbank fehlt. Es wird keine Ersatzdatenbank angelegt.", settings.DataSource);
            settings.Mode = SqliteOpenMode.ReadWrite;
        }
        return settings.ToString();
    }

    // Explicit export keeps the original intact and also includes committed WAL data.
    public static void ExportEncrypted(IConfiguration configuration, string root)
    {
        var target = new SqliteConnectionStringBuilder(configuration.GetConnectionString("DefaultConnection"));
        var targetPath = Path.GetFullPath(target.DataSource, root);
        var sourcePath = Path.Combine(root, "tt_website.db");
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (File.Exists(targetPath) || sourcePath.Equals(targetPath, comparison))
            throw new InvalidOperationException("Zieldatei existiert bereits oder entspricht der Quelldatei.");
        if (!File.Exists(sourcePath)) throw new FileNotFoundException("Quelldatenbank fehlt.", sourcePath);
        var keyPath = KeyPath(configuration, root);
        EnsureOutsideWebRoot(root, keyPath, configuration);
        if (!File.Exists(keyPath) && string.IsNullOrWhiteSpace(configuration["DatabaseSecurity:Key"]))
            throw new InvalidOperationException("Der bestehende Datenbankschlüssel fehlt. Es wird kein neuer Schlüssel erzeugt.");
        var encrypted = new SqliteConnectionStringBuilder(GetConnectionString(configuration, root, requireExisting: false));
        // Only publish the destination after validation. Failed exports leave no partial target.
        var temporaryPath = targetPath + "." + Guid.NewGuid().ToString("N") + ".tmp.db";
        encrypted.DataSource = temporaryPath;
        encrypted.Pooling = false;
        try
        {
            ExportAndValidate(sourcePath, encrypted);
            File.Move(temporaryPath, targetPath);
        }
        finally
        {
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
        Console.WriteLine("Verschlüsselte Datenbank erstellt und geprüft. Original als lokale Sicherung behalten; nicht auf den Server kopieren.");
    }

    private static void ExportAndValidate(string sourcePath, SqliteConnectionStringBuilder encrypted)
    {
        using var source = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = sourcePath, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false }.ToString());
        source.Open();
        using var command = source.CreateCommand();
        command.CommandText = "ATTACH DATABASE $path AS encrypted KEY $key;";
        command.Parameters.AddWithValue("$path", encrypted.DataSource);
        command.Parameters.AddWithValue("$key", encrypted.Password);
        command.ExecuteNonQuery();
        command.Parameters.Clear();
        command.CommandText = "SELECT sqlcipher_export('encrypted'); DETACH DATABASE encrypted;";
        command.ExecuteNonQuery();
        using var check = new SqliteConnection(encrypted.ToString());
        check.Open();
        using var integrity = check.CreateCommand();
        integrity.CommandText = "PRAGMA integrity_check;";
        if (!Equals(integrity.ExecuteScalar(), "ok")) throw new InvalidOperationException("Integritätsprüfung fehlgeschlagen.");
    }

    private static void EnsureOutsideWebRoot(string root, string path, IConfiguration configuration)
    {
        var webRoot = Path.GetFullPath(Path.Combine(root, "wwwroot"));
        var uploads = configuration["Storage:UploadsPath"];
        if (WebFilePathValidator.IsWithin(webRoot, path)
            || (!string.IsNullOrWhiteSpace(uploads) && WebFilePathValidator.IsWithin(Path.GetFullPath(uploads, root), path)))
            throw new InvalidOperationException("Datenbank und Schlüssel dürfen nicht im öffentlichen wwwroot liegen.");
    }
}
