namespace serviceApp.Server.Features.ConsumptionRecords;

public static class UpdateConsumptionRecord
{
    public record Command(int Id, int VehicleId, decimal DieselAdded, decimal DieselPricePerLiter, DateTime Date, int Mileage, int? Hours) : ICommand<Response>;
    public record Response(int Id, int VehicleId, DateTime Date, decimal DieselAdded, decimal DieselPricePerLiter,
        decimal TotalCost, decimal? DieselConsumption, int Mileage);

    public class Handler(ApplicationDbContext context) : ICommandHandler<Command, Response>
    {
        private readonly ApplicationDbContext context = context;

        public async Task<Result<Response>> Handle(Command request, CancellationToken cancellationToken)
        {

            var consumptionRecord = await context.ConsumptionRecords
                .Include(c => c.MileageHistory)
                .ThenInclude(m => m!.Vehicle)
                .ThenInclude(v => v!.MileageHistories)
                .FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken);

            if (consumptionRecord == null)
            {
                return Result.Fail<Response>($"ConsumptionRecord with ID {request.Id} not found.");
            }

            consumptionRecord.VehicleId = request.VehicleId;
            consumptionRecord.DieselAdded = request.DieselAdded;
            consumptionRecord.DieselPricePerLiter = request.DieselPricePerLiter;
            consumptionRecord.Date = request.Date;


            var updatedMileage = await UpdateMilage(consumptionRecord.MileageHistoryId, request, cancellationToken);
            consumptionRecord.MileageHistoryId = updatedMileage.Id;


            context.ConsumptionRecords.Update(consumptionRecord);
            await context.SaveChangesAsync(cancellationToken);


            return Result.Ok(new Response(
                consumptionRecord.Id,
                consumptionRecord.VehicleId,
                consumptionRecord.Date,
                consumptionRecord.DieselAdded,
                consumptionRecord.DieselPricePerLiter,
                consumptionRecord.TotalCost,
                consumptionRecord.DieselConsumption,
                updatedMileage.Mileage
            ));

        }


        private async Task<MileageHistory> UpdateMilage(int mileageHistoryId, Command request, CancellationToken cancellationToken)
        {
            var mileage = await context.MileageHistories
                .FirstOrDefaultAsync(m => m.Id == mileageHistoryId, cancellationToken);

            if (mileage == null)
            {
                throw new InvalidOperationException($"MileageHistory with ID {mileageHistoryId} not found.");
            }


            mileage.Mileage = request.Mileage;
            mileage.Hours = request.Hours;
            // The mileage entry belongs to the consumption record's date. Using
            // DateTime.Now here moves an edited historical entry to the end of
            // the mileage history and makes per-km consumption use the wrong
            // previous mileage (or no previous mileage at all).
            mileage.VehicleId = request.VehicleId;
            mileage.RecordedDate = request.Date;

            context.MileageHistories.Update(mileage);
            await context.SaveChangesAsync(cancellationToken);

            return mileage;
        }
    }

    public class EndPoint : IEndpointDefinition
    {
        public void MapEndpoints(WebApplication app)
        {
            app.MapPut("api/consumption-record/{id}", async (ISender sender, int id, UpdateConsumptionRecord.Command command, CancellationToken cancellationToken) =>
            {
                if (id != command.Id)
                {
                    return Results.BadRequest("ConsumptionRecord ID mismatch.");
                }
                var result = await sender.Send(command, cancellationToken);
                if (result.Failure)
                {
                    return Results.NotFound(result.Error);
                }
                return Results.Ok(result.Value);
            }).RequireAuthorization(); ;
        }
    }
}


