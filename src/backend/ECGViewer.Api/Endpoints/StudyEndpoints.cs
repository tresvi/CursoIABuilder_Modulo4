using ECGViewer.Api.Models;
using ECGViewer.Api.Persistence;

namespace ECGViewer.Api.Endpoints;

public static class StudyEndpoints
{
    private static IResult NotFound(string message) =>
        Results.NotFound(new ErrorResponse(new ApiError(ErrorCodes.NotFound, message)));

    /// <summary>
    /// Historial de estudios guardados:
    /// - GET    /api/study          → el estudio más reciente (compatibilidad).
    /// - PUT    /api/study          → agrega un estudio nuevo al historial.
    /// - GET    /api/studies        → lista (id, nombre, fecha, muestras), más reciente primero.
    /// - GET    /api/studies/{id}   → restaura un estudio puntual.
    /// - DELETE /api/studies/{id}   → lo borra del historial.
    /// </summary>
    public static void MapStudyEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet(
            "/api/study",
            (StudyRepository repo) =>
            {
                var study = repo.GetLatest();
                return study is null
                    ? NotFound("No hay ningún estudio guardado.")
                    : Results.Ok(study);
            }
        );

        app.MapPut(
            "/api/study",
            (StudyDto study, StudyRepository repo) =>
            {
                if (study.Signal?.Samples is null || study.Signal.Samples.Count == 0)
                    return Results.BadRequest(
                        new ErrorResponse(
                            new ApiError(ErrorCodes.InvalidSignal, "La señal está vacía.")
                        )
                    );

                var saved = repo.Save(study);
                return Results.Ok(new SaveStudyResponse(saved.Id, saved.Name, saved.SavedAt));
            }
        );

        app.MapGet("/api/studies", (StudyRepository repo) => Results.Ok(repo.List()));

        app.MapGet(
            "/api/studies/{id:long}",
            (long id, StudyRepository repo) =>
            {
                var study = repo.Get(id);
                return study is null
                    ? NotFound($"No existe el estudio {id}.")
                    : Results.Ok(study);
            }
        );

        app.MapDelete(
            "/api/studies/{id:long}",
            (long id, StudyRepository repo) =>
                repo.Delete(id) ? Results.NoContent() : NotFound($"No existe el estudio {id}.")
        );
    }
}
