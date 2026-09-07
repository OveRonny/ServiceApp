using serviceApp.Server.Features.Autentication;

namespace serviceApp.Server.Features.MilegaHistory;

public static class CreateMileageHistory
{
    public record Command(int VehicleId, int Mileage, DateTime RecordedDate, int? Hours = null) : ICommand<Response>;

    public record Response(int Id, int VehicleId, int Mileage, DateTime RecordedDate, Guid FamilyId, int? Hours);

    public class Handler(ApplicationDbContext context, ICurrentUser currentUser) : ICommandHandler<Command, Response>
    {
        private readonly ApplicationDbContext context = context;
        private readonly ICurrentUser currentUser = currentUser;

        public async Task<Result<Response>> Handle(Command request, CancellationToken cancellationToken)
        {
            var familyId = await currentUser.GetFamilyIdAsync(cancellationToken);
            if (familyId is null)
                return Result.Fail<Response>("Not authenticated.");

            if (request.VehicleId <= 0 || request.Mileage < 0 || request.Hours < 0)
                return Result.Fail<Response>("Velg et kjøretøy og oppgi ikke-negative målerstander.");

            var mileageHistory = new MileageHistory
            {
                VehicleId = request.VehicleId,
                Mileage = request.Mileage,
                Hours = request.Hours,
                RecordedDate = request.RecordedDate,
                Type = MileageHistory.MileageType.Kilometerstand
            };
            context.MileageHistories.Add(mileageHistory);
            await context.SaveChangesAsync(cancellationToken);
            return new Response(mileageHistory.Id, mileageHistory.VehicleId, mileageHistory.Mileage, mileageHistory.RecordedDate, mileageHistory.FamilyId, mileageHistory.Hours);
        }
    }

    public class EndPoint : IEndpointDefinition
    {
        public void MapEndpoints(WebApplication app)
        {
            app.MapPost("api/mileagehistory", async (ISender sender, Command command, CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(command, cancellationToken);
                return result.Failure ? Results.BadRequest(result.Error) : Results.Ok(result.Value);
            }).RequireAuthorization();
        }
    }

}
