using NetTopologySuite.Features;
using NetTopologySuite.Geometries;
using NetUnify.Api.Models;
using NetUnify.Api.Services;

namespace NetUnify.Api.Tests;

public sealed class StedinImportProcessorTests
{
    private static readonly Guid JobId =
        Guid.Parse("00000000-0000-0000-0000-000000000030");

    private static readonly string SnapshotId = new string('a', 64);

    private static readonly GeometryFactory Factory =
        NetTopologySuite.NtsGeometryServices.Instance
            .CreateGeometryFactory(srid: 28992);

    [Fact]
    public void RepeatedOriginalIdsBecomeDifferentAssets()
    {
        var result = Process(
            (1, MakeFeature(Line(), "239753")),
            (3, MakeFeature(Line(), "239753")));

        Assert.Equal(2, result.Assets.Count);
        Assert.Empty(result.Quarantine);

        Assert.Equal(
            new[] { "1:239753", "3:239753" },
            result.Assets.Select(asset => asset.SourceRecordId).ToArray());

        Assert.Equal(
            2,
            result.Assets.Select(asset => asset.AssetId).Distinct().Count());

        Assert.All(result.Assets, asset =>
        {
            Assert.NotEqual(Guid.Empty, asset.AssetId);
            Assert.Equal(JobId, asset.JobId);
            Assert.Equal("Stedin", asset.Operator);
            Assert.Equal(
                "Stedin/Middenspanningsverbindingen/" + SnapshotId,
                asset.SourceDataset);
            Assert.Equal("electricity", asset.Discipline);
            Assert.Equal("cable", asset.AssetType);
            Assert.Equal("MV", asset.VoltageClass);
            Assert.Null(asset.VoltageKv);
            Assert.Null(asset.Material);
            Assert.Equal(28992, asset.Geometry.SRID);
        });
    }

    [Fact]
    public void SingleLineIsNormalizedAndPreserved()
    {
        var original = Line();

        var result = Process(
            (1, MakeFeature(original, "239753")));

        var geometry = Assert.Single(result.Assets).Geometry;
        var line = Assert.IsType<LineString>(
            geometry.GetGeometryN(0));

        Assert.Equal(1, geometry.NumGeometries);
        Assert.NotSame(original, line);
        Assert.True(original.EqualsExact(line));
        Assert.Equal(300d, geometry.Length);
        Assert.Equal(77700d, original.GetCoordinateN(0).X);
        Assert.Equal(78000d, original.GetCoordinateN(1).X);
    }

    [Fact]
    public void MultiplePathsArePreservedWithoutChangingSource()
    {
        var second = Factory.CreateLineString(
        [
            new Coordinate(77750, 451200),
            new Coordinate(77850, 451300)
        ]);

        var original = Factory.CreateMultiLineString(
        [
            Line(),
            second
        ]);

        var result = Process(
            (1, MakeFeature(original, "239753")));

        var geometry = Assert.Single(result.Assets).Geometry;

        Assert.Equal(2, geometry.NumGeometries);
        Assert.NotSame(original, geometry);
        Assert.True(original.EqualsExact(geometry));

        Assert.NotSame(
            original.GetGeometryN(0),
            geometry.GetGeometryN(0));

        Assert.NotSame(
            original.GetGeometryN(1),
            geometry.GetGeometryN(1));
    }

    [Fact]
    public void MissingIdAttributeIsQuarantined()
    {
        IFeature feature = new Feature(
            Line(), new AttributesTable());

        var result = Process((1, feature));

        Assert.Empty(result.Assets);
        Assert.Equal(
            "SOURCE_ID_MISSING",
            Assert.Single(result.Quarantine).ReasonCode);
    }

    [Theory]
    [InlineData(null, "SOURCE_ID_MISSING")]
    [InlineData("", "SOURCE_ID_MISSING")]
    [InlineData("   ", "SOURCE_ID_MISSING")]
    [InlineData(123, "SOURCE_ID_INVALID")]
    public void InvalidOriginalIdIsQuarantined(
        object? originalId,
        string expectedCode)
    {
        var result = Process(
            (1, MakeFeature(Line(), originalId)));

        Assert.Empty(result.Assets);

        var error = Assert.Single(result.Quarantine);

        Assert.Equal(JobId, error.JobId);
        Assert.Equal(1, error.RecordNumber);
        Assert.Null(error.SourceRecordId);
        Assert.Equal(expectedCode, error.ReasonCode);
    }

    [Theory]
    [InlineData("00123", "1:00123")]
    [InlineData("A:B/7", "1:A%3AB%2F7")]
    public void RecordReferencePreservesOriginalId(
        string originalId,
        string expectedReference)
    {
        var result = Process(
            (1, MakeFeature(Line(), originalId)));

        Assert.Equal(
            expectedReference,
            Assert.Single(result.Assets).SourceRecordId);
    }

    [Theory]
    [InlineData("null", "GEOMETRY_PATHS_MISSING")]
    [InlineData("empty", "GEOMETRY_PATHS_MISSING")]
    [InlineData("point", "GEOMETRY_TYPE_INVALID")]
    [InlineData("wrong-crs", "GEOMETRY_CRS_INVALID")]
    [InlineData("identical", "GEOMETRY_POINTS_IDENTICAL")]
    [InlineData("non-finite", "GEOMETRY_COORDINATE_INVALID")]
    public void InvalidGeometryIsQuarantined(
        string kind,
        string expectedCode)
    {
        Geometry? geometry = kind switch
        {
            "null" => null,
            "empty" => Factory.CreateMultiLineString(),
            "point" => Factory.CreatePoint(
                new Coordinate(77700, 451100)),
            "wrong-crs" => Line(srid: 4326),
            "identical" => Factory.CreateLineString(
            [
                new Coordinate(77700, 451100),
                new Coordinate(77700, 451100)
            ]),
            "non-finite" => Factory.CreateLineString(
            [
                new Coordinate(double.NaN, 451100),
                new Coordinate(78000, 451100)
            ]),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        var result = Process(
            (1, MakeFeature(geometry, "239753")));

        Assert.Empty(result.Assets);

        var error = Assert.Single(result.Quarantine);

        Assert.Equal("1:239753", error.SourceRecordId);
        Assert.Equal(expectedCode, error.ReasonCode);
    }

    [Fact]
    public void OneInvalidPathRejectsTheWholeRecord()
    {
        var invalidLine = Factory.CreateLineString(
        [
            new Coordinate(77700, 451100),
            new Coordinate(77700, 451100)
        ]);

        var geometry = Factory.CreateMultiLineString(
        [
            Line(),
            invalidLine
        ]);

        var result = Process(
            (1, MakeFeature(geometry, "239753")));

        Assert.Empty(result.Assets);
        Assert.Equal(
            "GEOMETRY_POINTS_IDENTICAL",
            Assert.Single(result.Quarantine).ReasonCode);
    }

    [Fact]
    public void DuplicateTechnicalReferencesWinOverGeometryFailure()
    {
        var result = Process(
            (1, MakeFeature(Line(), "239753")),
            (1, MakeFeature(null, "239753")));

        Assert.Empty(result.Assets);
        Assert.Equal(2, result.Quarantine.Count);

        Assert.All(result.Quarantine, error =>
        {
            Assert.Equal("1:239753", error.SourceRecordId);
            Assert.Equal("SOURCE_ID_DUPLICATE", error.ReasonCode);
        });
    }

    [Fact]
    public void EmptySelectionHasBalancedZeroCounts()
    {
        var result = Process();

        Assert.Equal(0, result.Read);
        Assert.Empty(result.Assets);
        Assert.Empty(result.Quarantine);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    public void InvalidSnapshotIdStopsEvenAnEmptyImport(
        string? snapshotId)
    {
        Assert.Throws<ArgumentException>(() =>
            StedinImportProcessor.Process(
                Array.Empty<(int RecordNumber, IFeature Feature)>(),
                snapshotId!,
                JobId));
    }

    [Fact]
    public void NonHexadecimalSnapshotIdIsRejected()
    {
        Assert.Throws<ArgumentException>(() =>
            StedinImportProcessor.Process(
                Array.Empty<(int RecordNumber, IFeature Feature)>(),
                new string('g', 64),
                JobId));
    }

    [Fact]
    public void DifferentSnapshotsHaveDifferentDatasetReferences()
    {
        var records = new[]
        {
            (RecordNumber: 1, Feature: MakeFeature(Line(), "239753"))
        };

        var first = StedinImportProcessor.Process(
            records, SnapshotId, JobId);

        var second = StedinImportProcessor.Process(
            records, new string('b', 64), JobId);

        var firstAsset = Assert.Single(first.Assets);
        var secondAsset = Assert.Single(second.Assets);

        Assert.NotEqual(
            firstAsset.SourceDataset,
            secondAsset.SourceDataset);

        Assert.Equal(
            firstAsset.SourceRecordId,
            secondAsset.SourceRecordId);
    }

    private static LineString Line(int srid = 28992)
    {
        var factory = NetTopologySuite.NtsGeometryServices.Instance
            .CreateGeometryFactory(srid: srid);

        return factory.CreateLineString(
        [
            new Coordinate(77700, 451100),
            new Coordinate(78000, 451100)
        ]);
    }

    private static IFeature MakeFeature(
        Geometry? geometry,
        object? originalId)
    {
        var attributes = new AttributesTable
        {
            { "Id", originalId }
        };

        return new Feature(geometry, attributes);
    }

    private static ImportResult Process(
        params (int RecordNumber, IFeature Feature)[] records)
    {
        var result = StedinImportProcessor.Process(
            records, SnapshotId, JobId);

        Assert.Equal(JobId, result.JobId);
        Assert.Equal("stedin-mv-v1", result.MappingVersion);
        Assert.Equal(records.Length, result.Read);
        Assert.Equal(
            result.Read,
            result.Assets.Count + result.Quarantine.Count);

        return result;
    }
}