using NetUnify.Api.Models;

namespace NetUnify.Api.Persistence;

public sealed class JobEntity
{
    public Guid Id { get; set; }
    public string SourceProfile { get; set; } = "";
    public string Operator { get; set; } = "";
    public string Dataset { get; set; } = "";
    public string Discipline { get; set; } = "electricity";
    public string MappingVersion { get; set; } = "";
    public string SelectionJson { get; set; } = "";
    public ImportJobStatus Status { get; set; }
    public string ActorId { get; set; } = "";
    public string? TraceId { get; set; }
    public long SubmittedAtUtcTicks { get; set; }
    public long? StartedAtUtcTicks { get; set; }
    public long? FinishedAtUtcTicks { get; set; }
    public Guid? RetryOf { get; set; }
    public bool CancelRequested { get; set; }
    public long? Read { get; set; }
    public long? Accepted { get; set; }
    public long? Quarantined { get; set; }
    public bool CountsAreFinal { get; set; }
    public string? ErrorCode { get; set; }
    public Guid? ClaimToken { get; set; }
    public long Revision { get; set; }
}

public sealed class WorkerSlotEntity
{
    public int Id { get; set; }
    public Guid? JobId { get; set; }
    public Guid? Token { get; set; }
    public string? WorkerId { get; set; }
    public long? LeaseUntilUtcTicks { get; set; }
    public long Revision { get; set; }
}

public sealed class IdempotencyEntity
{
    public Guid Id { get; set; }
    public string ActorId { get; set; } = "";
    public string Key { get; set; } = "";
    public string RequestHash { get; set; } = "";
    public Guid JobId { get; set; }
}

public sealed class SnapshotEntity
{
    public Guid Id { get; set; }
    public Guid JobId { get; set; }
    public string SourceProfile { get; set; } = "";
    public string MappingVersion { get; set; } = "";
    public string SourceDataset { get; set; } = "";
    public long RetrievedAtUtcTicks { get; set; }
    public long? SourceDateUtcTicks { get; set; }
    public long PublishedAtUtcTicks { get; set; }
    public string? QualityJson { get; set; }
}

public sealed class PublishedDatasetEntity
{
    public string SourceProfile { get; set; } = "";
    public Guid SnapshotId { get; set; }
}

public sealed class AssetEntity
{
    public Guid Id { get; set; }
    public Guid SnapshotId { get; set; }
    public Guid JobId { get; set; }
    public string Operator { get; set; } = "";
    public string SourceDataset { get; set; } = "";
    public string SourceRecordId { get; set; } = "";
    public string MappingVersion { get; set; } = "";
    public string Discipline { get; set; } = "";
    public string AssetType { get; set; } = "";
    public string VoltageClass { get; set; } = "";
    public double? VoltageKv { get; set; }
    public string? Material { get; set; }
    public byte[] GeometryWkb { get; set; } = [];
    public int Srid { get; set; }
    public double MinX { get; set; }
    public double MinY { get; set; }
    public double MaxX { get; set; }
    public double MaxY { get; set; }
}

public sealed class QuarantineEntity
{
    public Guid Id { get; set; }
    public Guid SnapshotId { get; set; }
    public Guid JobId { get; set; }
    public int RecordNumber { get; set; }
    public string? SourceRecordId { get; set; }
    public string ReasonCode { get; set; } = "";
}

public sealed class AuditEntity
{
    public Guid Id { get; set; }
    public Guid JobId { get; set; }
    public string EventType { get; set; } = "";
    public string ActorId { get; set; } = "";
    public ImportJobStatus? FromStatus { get; set; }
    public ImportJobStatus ToStatus { get; set; }
    public long AtUtcTicks { get; set; }
    public string? ErrorCode { get; set; }
    public string? TraceId { get; set; }
}
