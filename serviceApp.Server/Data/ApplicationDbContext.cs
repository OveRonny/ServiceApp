using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using serviceApp.Server.Features.MealPlanning;
using System.Security.Claims;

namespace serviceApp.Server.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public DbSet<MealShoppingList> MealShoppingLists => Set<MealShoppingList>();
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly Guid? _familyId;

    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options,
                                IHttpContextAccessor httpContextAccessor)
        : base(options)
    {
        _httpContextAccessor = httpContextAccessor;
        var fidStr = httpContextAccessor.HttpContext?.User?.FindFirstValue("fid");
        if (Guid.TryParse(fidStr, out var fid))
            _familyId = fid;
    }

    private Guid? CurrentFamilyId
    {
        get
        {
            var fidStr = _httpContextAccessor.HttpContext?.User?.FindFirstValue("fid");
            return Guid.TryParse(fidStr, out var fid) ? fid : null;
        }
    }

    // Helper method for query filters
    private bool FamilyFilter(Guid? entityFamilyId) =>
        _httpContextAccessor.HttpContext == null || (CurrentFamilyId != null && entityFamilyId == CurrentFamilyId);

    public DbSet<Vehicle> Vehicles { get; set; }
    public DbSet<Owner> Owner { get; set; }
    public DbSet<InsurancePolicy> InsurancePolicies { get; set; }
    public DbSet<MileageHistory> MileageHistories { get; set; }
    public DbSet<VehicleInventory> VehicleInventories { get; set; }
    public DbSet<Supplier> Suppliers { get; set; }
    public DbSet<Parts> Parts { get; set; }
    public DbSet<ConsumptionRecord> ConsumptionRecords { get; set; }
    public DbSet<ServiceType> ServiceTypes { get; set; }
    public DbSet<ServiceRecord> ServiceRecords { get; set; }
    public DbSet<ServiceCompany> ServiceCompanies { get; set; }
    public DbSet<ImageFile> ImageFiles { get; set; }
    public DbSet<MediaItem> MediaItems { get; set; }
    public DbSet<Genre> Genres { get; set; }
    public DbSet<MediaItemGenre> MediaItemGenres { get; set; }
    public DbSet<WatchHistory> WatchHistories { get; set; }
    public DbSet<Episode> Episodes { get; set; }
    public DbSet<Season> Seasons { get; set; }
    public DbSet<WatchlistItem> WatchlistItems { get; set; }
    public DbSet<serviceApp.Server.Entities.FoodStorage.FoodProduct> FoodProducts { get; set; }
    public DbSet<serviceApp.Server.Entities.FoodStorage.FoodStockItem> FoodStockItems { get; set; }
    public DbSet<serviceApp.Server.Entities.FoodStorage.FoodStore> FoodStores { get; set; }
    public DbSet<serviceApp.Server.Entities.FoodStorage.FoodPurchase> FoodPurchases { get; set; }
    public DbSet<serviceApp.Server.Entities.FoodStorage.FoodStorageLocation> FoodStorageLocations { get; set; }
    public DbSet<serviceApp.Server.Entities.FoodStorage.FoodCategory> FoodCategories { get; set; }
    public DbSet<serviceApp.Server.Entities.FoodStorage.FoodStockWithdrawal> FoodStockWithdrawals { get; set; }
    public DbSet<serviceApp.Server.Entities.FoodStorage.FoodStockBatch> FoodStockBatches { get; set; }



    public DbSet<FoodRecipe> FoodRecipes { get; set; }
    public DbSet<FoodRecipeIngredient> FoodRecipeIngredients { get; set; }
    public DbSet<FoodMealPlanEntry> FoodMealPlanEntries { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<FoodRecipe>(b =>
        {
            b.HasQueryFilter(x => _familyId != null && x.FamilyId == _familyId);
            b.HasIndex(x => new { x.FamilyId, x.Name });
        });
        modelBuilder.Entity<FoodRecipeIngredient>(b =>
        {
            b.HasQueryFilter(x => _familyId != null && x.FamilyId == _familyId);
            b.HasOne(x => x.FoodRecipe).WithMany(x => x.Ingredients)
                .HasForeignKey(x => x.FoodRecipeId).OnDelete(DeleteBehavior.Cascade);
            b.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<FoodMealPlanEntry>(b =>
        {
            b.HasQueryFilter(x => _familyId != null && x.FamilyId == _familyId);
            b.HasIndex(x => new { x.FamilyId, x.Date });
            b.HasOne(x => x.FoodRecipe).WithMany().HasForeignKey(x => x.FoodRecipeId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ApplicationUser>(b =>
        {
            b.Property(u => u.FamilyId)
             .HasDefaultValueSql("NEWID()"); // DB-side default
            b.HasIndex(u => u.FamilyId);
        });

        // Multi-tenant query filters (deny-by-default when _familyId is null)
        modelBuilder.Entity<Vehicle>()
            .HasQueryFilter(v => _familyId != null && v.FamilyId == _familyId);

        modelBuilder.Entity<Owner>()
            .HasQueryFilter(o => _familyId != null && o.FamilyId == _familyId);

        modelBuilder.Entity<ConsumptionRecord>(b =>
        {
            b.HasQueryFilter(c => _familyId != null && c.FamilyId == _familyId);
            b.Property(c => c.DieselPricePerLiter).HasPrecision(18, 2);
            b.Property(c => c.DieselAdded).HasPrecision(18, 2);
        });

        modelBuilder.Entity<InsurancePolicy>(b =>
        {
            b.HasQueryFilter(i => _familyId != null && i.FamilyId == _familyId);
            b.Property(i => i.AnnualPrice).HasPrecision(18, 2);
            b.Property(p => p.TraficInsurancePrice).HasPrecision(18, 2);

        });

        modelBuilder.Entity<Parts>(b =>
        {
            b.HasQueryFilter(p => _familyId != null && p.FamilyId == _familyId);
            b.Property(p => p.Price).HasPrecision(18, 2);
            b.HasIndex(p => new { p.FamilyId });
        });

        modelBuilder.Entity<VehicleInventory>(b =>
        {
            b.HasQueryFilter(v => _familyId != null && v.FamilyId == _familyId);
            b.Property(v => v.Cost).HasPrecision(18, 2);
            b.Property(v => v.QuantityInStock).HasPrecision(18, 2);
            b.Property(v => v.ReorderThreshold).HasPrecision(18, 2);
            b.HasIndex(v => new { v.FamilyId, v.VehicleId });
        });

        modelBuilder.Entity<ServiceRecord>(b =>
        {
            b.HasQueryFilter(s => _familyId != null && s.FamilyId == _familyId);
            b.Property(s => s.Cost).HasPrecision(18, 2);
            b.HasIndex(s => new { s.FamilyId, s.VehicleId });
        });

        modelBuilder.Entity<MileageHistory>()
            .HasQueryFilter(m => _familyId != null && m.FamilyId == _familyId);



        // Optional: additional helpful indexes

        modelBuilder.Entity<ServiceCompany>().HasIndex(x => new { x.FamilyId });
        modelBuilder.Entity<Owner>().HasIndex(x => new { x.FamilyId });
        modelBuilder.Entity<Vehicle>().HasIndex(x => new { x.FamilyId });

        modelBuilder.Entity<MediaItemGenre>()
           .HasKey(x => new { x.MediaItemId, x.GenreId });

        modelBuilder.Entity<MediaItemGenre>()
            .HasOne(x => x.MediaItem)
            .WithMany(x => x.MediaItemGenres)
            .HasForeignKey(x => x.MediaItemId);

        modelBuilder.Entity<MediaItemGenre>()
            .HasOne(x => x.Genre)
            .WithMany(x => x.MediaItemGenres)
            .HasForeignKey(x => x.GenreId);

        modelBuilder.Entity<Genre>()
        .HasIndex(g => g.Name)
        .IsUnique();

        modelBuilder.Entity<WatchHistory>()
        .HasIndex(x => new { x.UserId, x.MediaItemId, x.SeasonId, x.EpisodeId });



        modelBuilder.Entity<Season>()
        .HasIndex(x => new { x.MediaItemId, x.SeasonNumber })
        .IsUnique();

        modelBuilder.Entity<MediaItem>()
        .HasIndex(x => new { x.TmdbId, x.Type })
        .IsUnique();

        modelBuilder.Entity<WatchlistItem>()
        .HasIndex(x => new { x.UserId, x.MediaItemId })
        .IsUnique();

        modelBuilder.Entity<serviceApp.Server.Entities.FoodStorage.FoodProduct>(b =>
        {
            b.HasIndex(x => x.Barcode).IsUnique().HasFilter("[Barcode] <> ''");
        });

        modelBuilder.Entity<serviceApp.Server.Entities.FoodStorage.FoodStockItem>(b =>
        {
            b.HasQueryFilter(x => _familyId != null && x.FamilyId == _familyId);
            b.HasIndex(x => new { x.FamilyId, x.BestBeforeDate });
            b.HasIndex(x => new { x.FamilyId, x.FrozenDate });
            b.HasIndex(x => new { x.FamilyId, x.FoodProductId }).IsUnique();
            b.HasOne(x => x.FoodProduct).WithMany(x => x.StockItems)
                .HasForeignKey(x => x.FoodProductId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<serviceApp.Server.Entities.FoodStorage.FoodStockBatch>(b =>
        {
            b.HasQueryFilter(x => _familyId != null && x.FamilyId == _familyId);
            b.HasIndex(x => new { x.FamilyId, x.FoodStockItemId, x.BestBeforeDate });
            b.HasOne(x => x.FoodStockItem).WithMany(x => x.Batches)
                .HasForeignKey(x => x.FoodStockItemId).OnDelete(DeleteBehavior.Cascade);
        }); modelBuilder.Entity<serviceApp.Server.Entities.FoodStorage.FoodStore>(b =>
        {
            b.HasQueryFilter(x => _familyId != null && x.FamilyId == _familyId);
            b.HasIndex(x => new { x.FamilyId, x.Name }).IsUnique();
        });

        modelBuilder.Entity<serviceApp.Server.Entities.FoodStorage.FoodStorageLocation>(b =>
        {
            b.HasQueryFilter(x => _familyId != null && x.FamilyId == _familyId);
            b.HasIndex(x => new { x.FamilyId, x.Name }).IsUnique();
        });

        modelBuilder.Entity<serviceApp.Server.Entities.FoodStorage.FoodCategory>(b =>
        {
            b.HasQueryFilter(x => _familyId != null && x.FamilyId == _familyId);
            b.HasIndex(x => new { x.FamilyId, x.Name }).IsUnique();
            b.HasMany(x => x.StockItems).WithOne(x => x.FoodCategory)
                .HasForeignKey(x => x.FoodCategoryId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<serviceApp.Server.Entities.FoodStorage.FoodPurchase>(b =>
        {
            b.HasQueryFilter(x => _familyId != null && x.FamilyId == _familyId);
            b.HasIndex(x => new { x.FamilyId, x.FoodProductId, x.PurchasedDate });
            b.HasOne(x => x.FoodProduct).WithMany()
                .HasForeignKey(x => x.FoodProductId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.FoodStore).WithMany(x => x.Purchases)
                .HasForeignKey(x => x.FoodStoreId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<serviceApp.Server.Entities.FoodStorage.FoodStockWithdrawal>(b =>
        {
            b.HasQueryFilter(x => _familyId != null && x.FamilyId == _familyId);
            b.HasIndex(x => new { x.FamilyId, x.RemovedAt });
            b.HasOne(x => x.FoodProduct).WithMany().HasForeignKey(x => x.FoodProductId)
                .OnDelete(DeleteBehavior.Restrict);
        });



    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        // Stamp FamilyId on inserts for all tracked entities that have a FamilyId property
        if (_familyId is Guid fid)
        {
            foreach (var entry in ChangeTracker.Entries()
                         .Where(e => e.State == EntityState.Added))
            {
                var familyProp = entry.Properties.FirstOrDefault(p => p.Metadata.Name == nameof(ServiceRecord.FamilyId));
                if (familyProp != null)
                {
                    var current = familyProp.CurrentValue as Guid?;
                    if (current is null || current == Guid.Empty)
                        familyProp.CurrentValue = fid;
                }
            }
        }

        return base.SaveChangesAsync(cancellationToken);
    }
}
