using ECGViewer.Api.Models;
using ECGViewer.Api.Persistence;
using Microsoft.Data.Sqlite;

namespace ECGViewer.Tests;

public class StudyRepositoryTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(
        Path.GetTempPath(),
        $"ecgviewer-test-{Guid.NewGuid():N}.db"
    );

    private StudyDto SampleStudy(double firstV, string? name = null) =>
        new(
            new SignalDto(new List<SampleDto> { new(0, firstV), new(0.004, firstV + 1) }, 250),
            new List<MarkerDto> { new("m1", 1.0, "artefacto") },
            new FilterConfigDto(FilterType.LowPass, null, 40),
            new CropDto(0, 0.004),
            Name: name
        );

    [Fact]
    public void GetLatest_devuelve_null_cuando_no_hay_estudios()
    {
        var repo = new StudyRepository(_dbPath);
        Assert.Null(repo.GetLatest());
        Assert.Empty(repo.List());
    }

    [Fact]
    public void Save_luego_Get_restaura_el_estudio()
    {
        var repo = new StudyRepository(_dbPath);
        var saved = repo.Save(SampleStudy(0.5, "Paciente A"));

        var restored = repo.Get(saved.Id);
        Assert.NotNull(restored);
        Assert.Equal(saved.Id, restored!.Id);
        Assert.Equal("Paciente A", restored.Name);
        Assert.Equal(0.5, restored.Signal.Samples[0].V);
        Assert.Single(restored.Markers);
        Assert.Equal("artefacto", restored.Markers[0].Label);
        Assert.Equal(FilterType.LowPass, restored.Filter!.Type);
        Assert.Equal(0.004, restored.Crop!.ToTime, 6);
        Assert.NotNull(restored.SavedAt);
    }

    [Fact]
    public void Save_agrega_al_historial_sin_reemplazar()
    {
        var repo = new StudyRepository(_dbPath);
        var first = repo.Save(SampleStudy(0.5, "Primero"));
        var second = repo.Save(SampleStudy(9.9, "Segundo"));

        var list = repo.List();
        Assert.Equal(2, list.Count);
        // Más reciente primero.
        Assert.Equal(second.Id, list[0].Id);
        Assert.Equal(first.Id, list[1].Id);
        Assert.Equal(2, list[0].SampleCount);

        Assert.Equal(9.9, repo.GetLatest()!.Signal.Samples[0].V);
        Assert.Equal(0.5, repo.Get(first.Id)!.Signal.Samples[0].V);
    }

    [Fact]
    public void Save_sin_nombre_genera_uno_con_la_fecha()
    {
        var repo = new StudyRepository(_dbPath);
        var saved = repo.Save(SampleStudy(0.5));
        Assert.StartsWith("Estudio ", saved.Name);
    }

    [Fact]
    public void Delete_quita_el_estudio_del_historial()
    {
        var repo = new StudyRepository(_dbPath);
        var saved = repo.Save(SampleStudy(0.5));

        Assert.True(repo.Delete(saved.Id));
        Assert.Null(repo.Get(saved.Id));
        Assert.False(repo.Delete(saved.Id));
    }

    [Fact]
    public void Migra_el_estudio_unico_de_la_tabla_anterior()
    {
        // Base con el esquema previo: tabla `Study` con un único estudio en Id = 1.
        using (var conn = new SqliteConnection($"Data Source={_dbPath}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText =
                @"CREATE TABLE Study (Id INTEGER PRIMARY KEY CHECK (Id = 1), Json TEXT NOT NULL, SavedAt TEXT NOT NULL);
                  INSERT INTO Study VALUES (1,
                    '{""signal"":{""samples"":[{""t"":0,""v"":0.7}],""fs"":250},""markers"":[],""filter"":null,""crop"":null}',
                    '2026-01-02T03:04:05.0000000+00:00');";
            cmd.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools();

        var repo = new StudyRepository(_dbPath);

        var list = repo.List();
        Assert.Single(list);
        Assert.Equal("Estudio migrado", list[0].Name);
        Assert.Equal(0.7, repo.Get(list[0].Id)!.Signal.Samples[0].V);

        // La migración corre una sola vez: reabrir no duplica.
        Assert.Single(new StudyRepository(_dbPath).List());
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath))
            File.Delete(_dbPath);
    }
}
