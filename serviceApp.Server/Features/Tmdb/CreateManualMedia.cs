using System.Security.Claims;

namespace serviceApp.Server.Features.Tmdb;

public static class CreateManualMedia
{
    public record Command(string Title, string? Overview, string MediaType,
        DateTime? ReleaseDate, int? DurationMinutes, int[]? EpisodesPerSeason,
        StreamingService? StreamingService, int[]? GenreIds = null);

    public class Endpoint : IEndpointDefinition
    {
        public void MapEndpoints(WebApplication app)
        {
            app.MapPost("/api/media/manual", async (Command command, ApplicationDbContext db,
                ClaimsPrincipal user, CancellationToken ct) =>
            {
                var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
                if (string.IsNullOrEmpty(userId)) return Results.Unauthorized();
                if (string.IsNullOrWhiteSpace(command.Title) || command.Title.Trim().Length > 300)
                    return Results.BadRequest("Tittel må inneholde mellom 1 og 300 tegn.");
                if (command.Overview?.Length > 10000)
                    return Results.BadRequest("Beskrivelsen kan ha maksimalt 10 000 tegn.");
                if (command.MediaType is not ("movie" or "tv"))
                    return Results.BadRequest("Velg film eller TV-serie.");
                if (command.DurationMinutes is <= 0 or > 10000)
                    return Results.BadRequest("Spilletid må være mellom 1 og 10 000 minutter.");
                if (command.StreamingService.HasValue && !Enum.IsDefined(command.StreamingService.Value))
                    return Results.BadRequest("Ugyldig strømmetjeneste.");

                var isSeries = command.MediaType == "tv";
                var counts = command.EpisodesPerSeason ?? [];
                if (isSeries && (counts.Length is < 1 or > 100 || counts.Any(n => n is < 1 or > 1000)
                    || counts.Sum(n => (long)n) > 10000))
                    return Results.BadRequest("Oppgi 1–100 sesonger med 1–1000 episoder hver, maksimalt 10 000 episoder totalt.");

                var genreIds = (command.GenreIds ?? []).Distinct().ToArray();
                if (genreIds.Length > 100 || genreIds.Any(id => id <= 0))
                    return Results.BadRequest("Ugyldig sjangervalg.");
                if (await db.Genres.CountAsync(g => genreIds.Contains(g.Id), ct) != genreIds.Length)
                    return Results.BadRequest("En valgt sjanger finnes ikke lenger. Last siden på nytt.");

                var strategy = db.Database.CreateExecutionStrategy();
                var id = await strategy.ExecuteAsync(async () =>
                {
                    db.ChangeTracker.Clear();
                    await using var transaction = await db.Database.BeginTransactionAsync(ct);
                    var media = new MediaItem
                    {
                        Title = command.Title.Trim(), Overview = command.Overview?.Trim(),
                        Type = isSeries ? MediaType.Series : MediaType.Movie,
                        ReleaseDate = command.ReleaseDate,
                        DurationMinutes = isSeries ? null : command.DurationMinutes,
                        AverageEpisodeMinutes = isSeries ? command.DurationMinutes : null,
                        Seasons = isSeries ? counts.Length : null,
                        Episodes = isSeries ? counts.Sum() : null
                    };
                    if (isSeries)
                    {
                        for (var i = 0; i < counts.Length; i++)
                        {
                            var season = new Season { SeasonNumber = i + 1, Name = $"Sesong {i + 1}", EpisodeCount = counts[i] };
                            for (var episode = 1; episode <= counts[i]; episode++)
                                season.Episodes.Add(new Episode { EpisodeNumber = episode, Name = $"Episode {episode}" });
                            media.SeasonsNav.Add(season);
                        }
                    }
                    foreach (var genreId in genreIds)
                        media.MediaItemGenres.Add(new MediaItemGenre { GenreId = genreId });
                    db.MediaItems.Add(media);
                    await db.SaveChangesAsync(ct);
                    // Existing routes use TmdbId. Negative database identities identify local content
                    // without colliding with TMDB IDs. The temporary zero is never committed.
                    media.TmdbId = -media.Id;
                    db.WatchlistItems.Add(new WatchlistItem
                    {
                        UserId = userId, MediaItem = media, AddedAt = DateTime.UtcNow,
                        StreamingService = command.StreamingService
                    });
                    await db.SaveChangesAsync(ct);
                    await transaction.CommitAsync(ct);
                    return media.TmdbId;
                });
                return Results.Ok(new { TmdbId = id });
            }).RequireAuthorization();
        }
    }
}
