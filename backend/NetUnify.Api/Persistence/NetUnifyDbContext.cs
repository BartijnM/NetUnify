using Microsoft.EntityFrameworkCore;

namespace NetUnify.Api.Persistence;

public class NetUnifyDbContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<JobEntity> Jobs => Set<JobEntity>();
    public DbSet<WorkerSlotEntity> WorkerSlots => Set<WorkerSlotEntity>();
    public DbSet<IdempotencyEntity> IdempotencyKeys => Set<IdempotencyEntity>();
    public DbSet<SnapshotEntity> Snapshots => Set<SnapshotEntity>();
    public DbSet<PublishedDatasetEntity> PublishedDatasets => Set<PublishedDatasetEntity>();
    public DbSet<AssetEntity> Assets => Set<AssetEntity>();
    public DbSet<QuarantineEntity> Quarantine => Set<QuarantineEntity>();
    public DbSet<AuditEntity> Audit => Set<AuditEntity>();
    public DbSet<LocalUserEntity> LocalUsers => Set<LocalUserEntity>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        var job = model.Entity<JobEntity>();
        job.ToTable("ImportJobs");
        job.HasKey(x => x.Id);
        job.Property(x => x.SourceProfile).HasMaxLength(64).IsRequired();
        job.Property(x => x.Operator).HasMaxLength(32).IsRequired();
        job.Property(x => x.Dataset).HasMaxLength(256).IsRequired();
        job.Property(x => x.Discipline).HasMaxLength(32).IsRequired();
        job.Property(x => x.MappingVersion).HasMaxLength(64).IsRequired();
        job.Property(x => x.SelectionJson).HasMaxLength(1024).IsRequired();
        job.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        job.Property(x => x.ActorId).HasMaxLength(200).IsRequired();
        job.Property(x => x.TraceId).HasMaxLength(64);
        job.Property(x => x.ErrorCode).HasMaxLength(64);
        job.Property(x => x.Revision).IsConcurrencyToken();
        job.HasIndex(x => new { x.Status, x.SubmittedAtUtcTicks, x.Id });
        job.HasOne<JobEntity>().WithMany().HasForeignKey(x => x.RetryOf)
            .OnDelete(DeleteBehavior.Restrict);

        var slot = model.Entity<WorkerSlotEntity>();
        slot.ToTable("WorkerSlots");
        slot.HasKey(x => x.Id);
        slot.Property(x => x.Id).ValueGeneratedNever();
        slot.Property(x => x.WorkerId).HasMaxLength(128);
        slot.Property(x => x.Revision).IsConcurrencyToken();
        slot.HasOne<JobEntity>().WithMany().HasForeignKey(x => x.JobId)
            .OnDelete(DeleteBehavior.Restrict);
        slot.HasData(new WorkerSlotEntity { Id = 1, Revision = 0 });

        var key = model.Entity<IdempotencyEntity>();
        key.ToTable("JobIdempotencyKeys");
        key.HasKey(x => x.Id);
        key.Property(x => x.ActorId).HasMaxLength(200).UseCollation(Database.IsSqlServer() ? "Latin1_General_100_BIN2" : "BINARY").IsRequired();
        key.Property(x => x.Key).HasMaxLength(128).UseCollation(Database.IsSqlServer() ? "Latin1_General_100_BIN2" : "BINARY").IsRequired();
        key.Property(x => x.RequestHash).HasMaxLength(64).IsUnicode(false).IsRequired();
        key.HasIndex(x => new { x.ActorId, x.Key }).IsUnique();
        key.HasOne<JobEntity>().WithMany().HasForeignKey(x => x.JobId)
            .OnDelete(DeleteBehavior.Restrict);

        var snapshot = model.Entity<SnapshotEntity>();
        snapshot.ToTable("DatasetSnapshots");
        snapshot.HasKey(x => x.Id);
        snapshot.Property(x => x.SourceProfile).HasMaxLength(64).IsRequired();
        snapshot.Property(x => x.MappingVersion).HasMaxLength(64).IsRequired();
        snapshot.Property(x => x.SourceDataset).HasMaxLength(512).IsRequired();
        snapshot.Property(x => x.QualityJson).HasMaxLength(2048);
        snapshot.HasIndex(x => x.JobId).IsUnique();
        snapshot.HasOne<JobEntity>().WithMany().HasForeignKey(x => x.JobId)
            .OnDelete(DeleteBehavior.Restrict);

        var published = model.Entity<PublishedDatasetEntity>();
        published.ToTable("PublishedDatasets");
        published.HasKey(x => x.SourceProfile);
        published.Property(x => x.SourceProfile).HasMaxLength(64);
        published.HasOne<SnapshotEntity>().WithMany().HasForeignKey(x => x.SnapshotId)
            .OnDelete(DeleteBehavior.Restrict);

        var asset = model.Entity<AssetEntity>();
        asset.ToTable("Assets");
        asset.HasKey(x => x.Id);
        asset.Property(x => x.Operator).HasMaxLength(32).IsRequired();
        asset.Property(x => x.SourceDataset).HasMaxLength(512).IsRequired();
        asset.Property(x => x.SourceRecordId).HasMaxLength(256).UseCollation(Database.IsSqlServer() ? "Latin1_General_100_BIN2" : "BINARY").IsRequired();
        asset.Property(x => x.MappingVersion).HasMaxLength(64).IsRequired();
        asset.Property(x => x.Discipline).HasMaxLength(32).IsRequired();
        asset.Property(x => x.AssetType).HasMaxLength(32).IsRequired();
        asset.Property(x => x.VoltageClass).HasMaxLength(16).IsRequired();
        asset.Property(x => x.Material).HasMaxLength(128);
        asset.Property(x => x.GeometryWkb).IsRequired();
        asset.HasIndex(x => new { x.SnapshotId, x.SourceRecordId }).IsUnique();
        asset.HasIndex(x => new { x.SnapshotId, x.MinX, x.MaxX });
        asset.HasOne<SnapshotEntity>().WithMany().HasForeignKey(x => x.SnapshotId)
            .OnDelete(DeleteBehavior.Restrict);
        asset.HasOne<JobEntity>().WithMany().HasForeignKey(x => x.JobId)
            .OnDelete(DeleteBehavior.Restrict);

        var error = model.Entity<QuarantineEntity>();
        error.ToTable("QuarantineRecords");
        error.HasKey(x => x.Id);
        error.Property(x => x.SourceRecordId).HasMaxLength(256);
        error.Property(x => x.ReasonCode).HasMaxLength(64).IsRequired();
        error.HasIndex(x => new { x.JobId, x.RecordNumber });
        error.HasOne<SnapshotEntity>().WithMany().HasForeignKey(x => x.SnapshotId)
            .OnDelete(DeleteBehavior.Restrict);
        error.HasOne<JobEntity>().WithMany().HasForeignKey(x => x.JobId)
            .OnDelete(DeleteBehavior.Restrict);

        var audit = model.Entity<AuditEntity>();
        audit.ToTable("JobAuditEvents");
        audit.HasKey(x => x.Id);
        audit.Property(x => x.EventType).HasMaxLength(64).IsRequired();
        audit.Property(x => x.ActorId).HasMaxLength(200).IsRequired();
        audit.Property(x => x.FromStatus).HasConversion<string>().HasMaxLength(16);
        audit.Property(x => x.ToStatus).HasConversion<string>().HasMaxLength(16);
        audit.Property(x => x.ErrorCode).HasMaxLength(64);
        audit.Property(x => x.TraceId).HasMaxLength(64);
        audit.HasIndex(x => new { x.JobId, x.AtUtcTicks, x.Id });
        audit.HasOne<JobEntity>().WithMany().HasForeignKey(x => x.JobId)
            .OnDelete(DeleteBehavior.Restrict);

        var user = model.Entity<LocalUserEntity>();
        user.ToTable("LocalUsers");
        user.HasKey(x => x.Id);
        user.Property(x => x.UserName).HasMaxLength(64)
            .UseCollation(Database.IsSqlServer() ? "Latin1_General_100_BIN2" : "BINARY").IsRequired();
        user.Property(x => x.PasswordHash).HasMaxLength(256).IsUnicode(false).IsRequired();
        user.Property(x => x.Role).HasMaxLength(16).IsRequired();
        user.Property(x => x.SecurityStamp).HasMaxLength(64).IsUnicode(false).IsRequired();
        user.Property(x => x.Revision).IsConcurrencyToken();
        user.HasIndex(x => x.UserName).IsUnique();
    }
}

public sealed class SqliteJobDbContext(DbContextOptions<SqliteJobDbContext> options)
    : NetUnifyDbContext(options);
public sealed class SqlServerJobDbContext(DbContextOptions<SqlServerJobDbContext> options)
    : NetUnifyDbContext(options);
