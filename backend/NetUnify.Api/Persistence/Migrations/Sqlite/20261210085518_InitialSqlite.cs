using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NetUnify.Api.Persistence.Migrations.Sqlite
{
    /// <inheritdoc />
    public partial class InitialSqlite : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ImportJobs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    SourceProfile = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Operator = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    Dataset = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    Discipline = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    MappingVersion = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    SelectionJson = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    ActorId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    TraceId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    SubmittedAtUtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                    StartedAtUtcTicks = table.Column<long>(type: "INTEGER", nullable: true),
                    FinishedAtUtcTicks = table.Column<long>(type: "INTEGER", nullable: true),
                    RetryOf = table.Column<Guid>(type: "TEXT", nullable: true),
                    CancelRequested = table.Column<bool>(type: "INTEGER", nullable: false),
                    Read = table.Column<long>(type: "INTEGER", nullable: true),
                    Accepted = table.Column<long>(type: "INTEGER", nullable: true),
                    Quarantined = table.Column<long>(type: "INTEGER", nullable: true),
                    CountsAreFinal = table.Column<bool>(type: "INTEGER", nullable: false),
                    ErrorCode = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    ClaimToken = table.Column<Guid>(type: "TEXT", nullable: true),
                    Revision = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ImportJobs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ImportJobs_ImportJobs_RetryOf",
                        column: x => x.RetryOf,
                        principalTable: "ImportJobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DatasetSnapshots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    JobId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SourceProfile = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    MappingVersion = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    SourceDataset = table.Column<string>(type: "TEXT", maxLength: 512, nullable: false),
                    RetrievedAtUtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                    SourceDateUtcTicks = table.Column<long>(type: "INTEGER", nullable: true),
                    PublishedAtUtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                    QualityJson = table.Column<string>(type: "TEXT", maxLength: 2048, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DatasetSnapshots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DatasetSnapshots_ImportJobs_JobId",
                        column: x => x.JobId,
                        principalTable: "ImportJobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "JobAuditEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    JobId = table.Column<Guid>(type: "TEXT", nullable: false),
                    EventType = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    ActorId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    FromStatus = table.Column<string>(type: "TEXT", maxLength: 16, nullable: true),
                    ToStatus = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    AtUtcTicks = table.Column<long>(type: "INTEGER", nullable: false),
                    ErrorCode = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true),
                    TraceId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobAuditEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_JobAuditEvents_ImportJobs_JobId",
                        column: x => x.JobId,
                        principalTable: "ImportJobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "JobIdempotencyKeys",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ActorId = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false, collation: "BINARY"),
                    Key = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false, collation: "BINARY"),
                    RequestHash = table.Column<string>(type: "TEXT", unicode: false, maxLength: 64, nullable: false),
                    JobId = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobIdempotencyKeys", x => x.Id);
                    table.ForeignKey(
                        name: "FK_JobIdempotencyKeys_ImportJobs_JobId",
                        column: x => x.JobId,
                        principalTable: "ImportJobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WorkerSlots",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false),
                    JobId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Token = table.Column<Guid>(type: "TEXT", nullable: true),
                    WorkerId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                    LeaseUntilUtcTicks = table.Column<long>(type: "INTEGER", nullable: true),
                    Revision = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkerSlots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WorkerSlots_ImportJobs_JobId",
                        column: x => x.JobId,
                        principalTable: "ImportJobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Assets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    SnapshotId = table.Column<Guid>(type: "TEXT", nullable: false),
                    JobId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Operator = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    SourceDataset = table.Column<string>(type: "TEXT", maxLength: 512, nullable: false),
                    SourceRecordId = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false, collation: "BINARY"),
                    MappingVersion = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Discipline = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    AssetType = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                    VoltageClass = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    VoltageKv = table.Column<double>(type: "REAL", nullable: true),
                    Material = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                    GeometryWkb = table.Column<byte[]>(type: "BLOB", nullable: false),
                    Srid = table.Column<int>(type: "INTEGER", nullable: false),
                    MinX = table.Column<double>(type: "REAL", nullable: false),
                    MinY = table.Column<double>(type: "REAL", nullable: false),
                    MaxX = table.Column<double>(type: "REAL", nullable: false),
                    MaxY = table.Column<double>(type: "REAL", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Assets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Assets_DatasetSnapshots_SnapshotId",
                        column: x => x.SnapshotId,
                        principalTable: "DatasetSnapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Assets_ImportJobs_JobId",
                        column: x => x.JobId,
                        principalTable: "ImportJobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PublishedDatasets",
                columns: table => new
                {
                    SourceProfile = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    SnapshotId = table.Column<Guid>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PublishedDatasets", x => x.SourceProfile);
                    table.ForeignKey(
                        name: "FK_PublishedDatasets_DatasetSnapshots_SnapshotId",
                        column: x => x.SnapshotId,
                        principalTable: "DatasetSnapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "QuarantineRecords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    SnapshotId = table.Column<Guid>(type: "TEXT", nullable: false),
                    JobId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RecordNumber = table.Column<int>(type: "INTEGER", nullable: false),
                    SourceRecordId = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                    ReasonCode = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QuarantineRecords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_QuarantineRecords_DatasetSnapshots_SnapshotId",
                        column: x => x.SnapshotId,
                        principalTable: "DatasetSnapshots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_QuarantineRecords_ImportJobs_JobId",
                        column: x => x.JobId,
                        principalTable: "ImportJobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "WorkerSlots",
                columns: new[] { "Id", "JobId", "LeaseUntilUtcTicks", "Revision", "Token", "WorkerId" },
                values: new object[] { 1, null, null, 0L, null, null });

            migrationBuilder.CreateIndex(
                name: "IX_Assets_JobId",
                table: "Assets",
                column: "JobId");

            migrationBuilder.CreateIndex(
                name: "IX_Assets_SnapshotId_MinX_MaxX",
                table: "Assets",
                columns: new[] { "SnapshotId", "MinX", "MaxX" });

            migrationBuilder.CreateIndex(
                name: "IX_Assets_SnapshotId_SourceRecordId",
                table: "Assets",
                columns: new[] { "SnapshotId", "SourceRecordId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DatasetSnapshots_JobId",
                table: "DatasetSnapshots",
                column: "JobId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ImportJobs_RetryOf",
                table: "ImportJobs",
                column: "RetryOf");

            migrationBuilder.CreateIndex(
                name: "IX_ImportJobs_Status_SubmittedAtUtcTicks_Id",
                table: "ImportJobs",
                columns: new[] { "Status", "SubmittedAtUtcTicks", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_JobAuditEvents_JobId_AtUtcTicks_Id",
                table: "JobAuditEvents",
                columns: new[] { "JobId", "AtUtcTicks", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_JobIdempotencyKeys_ActorId_Key",
                table: "JobIdempotencyKeys",
                columns: new[] { "ActorId", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_JobIdempotencyKeys_JobId",
                table: "JobIdempotencyKeys",
                column: "JobId");

            migrationBuilder.CreateIndex(
                name: "IX_PublishedDatasets_SnapshotId",
                table: "PublishedDatasets",
                column: "SnapshotId");

            migrationBuilder.CreateIndex(
                name: "IX_QuarantineRecords_JobId_RecordNumber",
                table: "QuarantineRecords",
                columns: new[] { "JobId", "RecordNumber" });

            migrationBuilder.CreateIndex(
                name: "IX_QuarantineRecords_SnapshotId",
                table: "QuarantineRecords",
                column: "SnapshotId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkerSlots_JobId",
                table: "WorkerSlots",
                column: "JobId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Assets");

            migrationBuilder.DropTable(
                name: "JobAuditEvents");

            migrationBuilder.DropTable(
                name: "JobIdempotencyKeys");

            migrationBuilder.DropTable(
                name: "PublishedDatasets");

            migrationBuilder.DropTable(
                name: "QuarantineRecords");

            migrationBuilder.DropTable(
                name: "WorkerSlots");

            migrationBuilder.DropTable(
                name: "DatasetSnapshots");

            migrationBuilder.DropTable(
                name: "ImportJobs");
        }
    }
}
