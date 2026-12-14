using System.Text.Json;
using System.Text.Json.Serialization;
using ECGViewer.Api.Models;
using Microsoft.Data.Sqlite;

namespace ECGViewer.Api.Persistence;

/// <summary>
/// Persiste el HISTORIAL de estudios en SQLite: cada "Guardar" agrega un estudio
/// nuevo (no reemplaza). Se puede listar, restaurar uno puntual o el más reciente,
/// y borrar. La persistencia ocurre solo por acción explícita del usuario
/// (Principio III).
/// </summary>
public sealed class StudyRepository
{
    private readonly string _connectionString;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public StudyRepository(string dbPath)
    {
        _connectionString = new SqliteConnectionStringBuilder { DataSource = dbPath }.ToString();
        EnsureCreated();
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }

    /// <summary>
    /// Crea la tabla `Studies` y migra, una sola vez, el estudio único de la tabla
    /// anterior `Study` (fila Id = 1) si existía.
    /// </summary>
    private void EnsureCreated()
    {
        using var conn = Open();
        using var tx = conn.BeginTransaction();

        using (var create = conn.CreateCommand())
        {
            create.Transaction = tx;
            create.CommandText =
                @"CREATE TABLE IF NOT EXISTS Studies (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Name TEXT NOT NULL,
                    SampleCount INTEGER NOT NULL,
                    SavedAt TEXT NOT NULL,
                    Json TEXT NOT NULL
                  );";
            create.ExecuteNonQuery();
        }

        using (var legacy = conn.CreateCommand())
        {
            legacy.Transaction = tx;
            legacy.CommandText =
                "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'Study';";
            var hasLegacy = Convert.ToInt64(legacy.ExecuteScalar()) > 0;
            if (hasLegacy)
                MigrateLegacy(conn, tx);
        }

        tx.Commit();
    }

    private static void MigrateLegacy(SqliteConnection conn, SqliteTransaction tx)
    {
        using var read = conn.CreateCommand();
        read.Transaction = tx;
        read.CommandText = "SELECT Json, SavedAt FROM Study WHERE Id = 1;";
        string? json = null;
        DateTimeOffset savedAt = default;
        using (var reader = read.ExecuteReader())
        {
            if (reader.Read())
            {
                json = reader.GetString(0);
                savedAt = DateTimeOffset.Parse(reader.GetString(1));
            }
        }

        var study = json is null ? null : JsonSerializer.Deserialize<StudyDto>(json, Json);
        if (study is not null)
            Insert(conn, tx, study with { Name = study.Name ?? "Estudio migrado" }, savedAt);

        using var drop = conn.CreateCommand();
        drop.Transaction = tx;
        drop.CommandText = "DROP TABLE Study;";
        drop.ExecuteNonQuery();
    }

    private static string DefaultName(DateTimeOffset savedAt) =>
        $"Estudio {savedAt.ToLocalTime():dd/MM/yyyy HH:mm}";

    private static StudySummary Insert(
        SqliteConnection conn,
        SqliteTransaction? tx,
        StudyDto study,
        DateTimeOffset savedAt
    )
    {
        var name = string.IsNullOrWhiteSpace(study.Name) ? DefaultName(savedAt) : study.Name.Trim();
        var stored = study with { SavedAt = savedAt, Name = name };
        var json = JsonSerializer.Serialize(stored, Json);
        var sampleCount = study.Signal.Samples.Count;

        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText =
            @"INSERT INTO Studies (Name, SampleCount, SavedAt, Json)
              VALUES ($name, $count, $savedAt, $json)
              RETURNING Id;";
        cmd.Parameters.AddWithValue("$name", name);
        cmd.Parameters.AddWithValue("$count", sampleCount);
        cmd.Parameters.AddWithValue("$savedAt", savedAt.ToString("O"));
        cmd.Parameters.AddWithValue("$json", json);
        var id = Convert.ToInt64(cmd.ExecuteScalar());
        return new StudySummary(id, name, savedAt, sampleCount);
    }

    /// <summary>Agrega un estudio nuevo al historial. Devuelve su resumen (id, nombre, fecha).</summary>
    public StudySummary Save(StudyDto study)
    {
        using var conn = Open();
        return Insert(conn, null, study, DateTimeOffset.UtcNow);
    }

    /// <summary>Historial de estudios, del más reciente al más antiguo (sin la señal).</summary>
    public IReadOnlyList<StudySummary> List()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText =
            "SELECT Id, Name, SavedAt, SampleCount FROM Studies ORDER BY SavedAt DESC, Id DESC;";
        using var reader = cmd.ExecuteReader();
        var items = new List<StudySummary>();
        while (reader.Read())
        {
            items.Add(
                new StudySummary(
                    reader.GetInt64(0),
                    reader.GetString(1),
                    DateTimeOffset.Parse(reader.GetString(2)),
                    reader.GetInt32(3)
                )
            );
        }
        return items;
    }

    /// <summary>Restaura un estudio puntual del historial, o null si no existe.</summary>
    public StudyDto? Get(long id)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Json FROM Studies WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        return Deserialize(cmd.ExecuteScalar() as string, id);
    }

    /// <summary>Restaura el estudio más reciente, o null si el historial está vacío.</summary>
    public StudyDto? GetLatest()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText =
            "SELECT Id, Json FROM Studies ORDER BY SavedAt DESC, Id DESC LIMIT 1;";
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? Deserialize(reader.GetString(1), reader.GetInt64(0)) : null;
    }

    /// <summary>Borra un estudio del historial. Devuelve false si no existía.</summary>
    public bool Delete(long id)
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM Studies WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        return cmd.ExecuteNonQuery() > 0;
    }

    private static StudyDto? Deserialize(string? json, long id)
    {
        if (json is null)
            return null;
        var study = JsonSerializer.Deserialize<StudyDto>(json, Json);
        return study is null ? null : study with { Id = id };
    }
}
