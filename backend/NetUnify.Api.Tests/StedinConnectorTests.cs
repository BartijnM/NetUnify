using System.Buffers.Binary;
using System.Text;
using NetTopologySuite.Features;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO.Esri;
using NetUnify.Api.Connectors;

namespace NetUnify.Api.Tests;

public sealed class StedinConnectorTests
{
    private const string RdWkt = """
        PROJCS["RD_New",
        GEOGCS["GCS_Amersfoort",
        DATUM["D_Amersfoort",
        SPHEROID["Bessel_1841",6377397.155,299.1528128]],
        PRIMEM["Greenwich",0.0],
        UNIT["Degree",0.0174532925199433]],
        PROJECTION["Double_Stereographic"],
        PARAMETER["False_Easting",155000.0],
        PARAMETER["False_Northing",463000.0],
        PARAMETER["Central_Meridian",5.38763888888889],
        PARAMETER["Scale_Factor",0.9999079],
        PARAMETER["Latitude_Of_Origin",52.15616055555555],
        UNIT["Meter",1.0]]
        """;

    [Fact]
    public void ReaderReturnsTheFirstThreeActiveRecords()
    {
        using var fixture = new Fixture();
        var connector = new StedinConnector();

        var records = connector.ReadSample(fixture.ShapefilePath);

        Assert.Equal(3, records.Count);
        Assert.Equal(
            new[] { 1, 2, 3 },
            records.Select(record => record.RecordNumber).ToArray());

        Assert.All(records, record =>
        {
            Assert.Equal("239753", record.Feature.Attributes["Id"]);

            var geometry = Assert.IsType<MultiLineString>(
                record.Feature.Geometry);

            Assert.Equal(28992, geometry.SRID);
            Assert.Equal(1, geometry.NumGeometries);
            Assert.Equal(2, geometry.NumPoints);
        });

        Assert.Equal(
            "Record 1",
            records[0].Feature.Attributes["Naam"]);
    }

    [Fact]
    public void DeletedRowsKeepTheFollowingPhysicalRecordNumbers()
    {
        using var fixture = new Fixture();

        var path = fixture.Component(".dbf");
        var bytes = File.ReadAllBytes(path);

        var headerLength = BinaryPrimitives.ReadUInt16LittleEndian(
            bytes.AsSpan(8, 2));

        // Een sterretje markeert de eerste DBF-rij als verwijderd.
        bytes[headerLength] = (byte)'*';
        File.WriteAllBytes(path, bytes);

        var records = new StedinConnector()
            .ReadSample(fixture.ShapefilePath);

        Assert.Equal(
            new[] { 2, 3, 4 },
            records.Select(record => record.RecordNumber).ToArray());

        Assert.Equal(
            "Record 2",
            records[0].Feature.Attributes["Naam"]);
    }

    [Fact]
    public async Task UnchangedFilesProduceTheSameSnapshotId()
    {
        using var fixture = new Fixture();
        var connector = new StedinConnector();

        var first = await connector.GetSnapshotIdAsync(
            fixture.ShapefilePath);

        var second = await connector.GetSnapshotIdAsync(
            fixture.ShapefilePath);

        Assert.Matches("^[0-9a-f]{64}$", first);
        Assert.Equal(first, second);
    }

    [Theory]
    [InlineData(".shp")]
    [InlineData(".shx")]
    [InlineData(".dbf")]
    [InlineData(".prj")]
    [InlineData(".cpg")]
    public async Task ChangingAnyComponentChangesTheSnapshotId(
        string extension)
    {
        using var fixture = new Fixture();
        var connector = new StedinConnector();

        var before = await connector.GetSnapshotIdAsync(
            fixture.ShapefilePath);

        // Alleen de vingerafdruk wordt hier getest.
        // Het gewijzigde bestand wordt daarna niet als shapefile gelezen.
        File.AppendAllText(
            fixture.Component(extension), " ", Encoding.UTF8);

        var after = await connector.GetSnapshotIdAsync(
            fixture.ShapefilePath);

        Assert.NotEqual(before, after);
    }

    [Theory]
    [InlineData(".shp")]
    [InlineData(".shx")]
    [InlineData(".dbf")]
    [InlineData(".prj")]
    [InlineData(".cpg")]
    public async Task MissingComponentStopsSnapshotCalculation(
        string extension)
    {
        using var fixture = new Fixture();

        File.Delete(fixture.Component(extension));

        await Assert.ThrowsAsync<FileNotFoundException>(() =>
            new StedinConnector().GetSnapshotIdAsync(
                fixture.ShapefilePath));
    }

    [Theory]
    [InlineData("1252")]
    [InlineData("unknown")]
    [InlineData("")]
    public void UnsupportedEncodingIsRejected(string encoding)
    {
        using var fixture = new Fixture();

        File.WriteAllText(
            fixture.Component(".cpg"), encoding);

        var exception = Assert.Throws<InvalidOperationException>(() =>
            new StedinConnector().ReadSample(
                fixture.ShapefilePath));

        Assert.Contains("UTF-8", exception.Message);
    }

    [Theory]
    [InlineData("utf-8")]
    [InlineData("65001")]
    public void SupportedUtf8NamesAreAccepted(string encoding)
    {
        using var fixture = new Fixture();

        File.WriteAllText(
            fixture.Component(".cpg"), encoding);

        var records = new StedinConnector()
            .ReadSample(fixture.ShapefilePath);

        Assert.Equal(3, records.Count);
    }

    [Theory]
    [InlineData("easting")]
    [InlineData("northing")]
    [InlineData("meridian")]
    [InlineData("scale")]
    [InlineData("ellipsoid")]
    [InlineData("unit")]
    [InlineData("datum")]
    [InlineData("projection")]
    public void IncorrectRdDefinitionIsRejected(string change)
    {
        using var fixture = new Fixture();

        var changedWkt = change switch
        {
            "easting" => RdWkt.Replace("155000.0", "500000.0"),
            "northing" => RdWkt.Replace("463000.0", "0.0"),
            "meridian" => RdWkt.Replace("5.38763888888889", "0.0"),
            "scale" => RdWkt.Replace("0.9999079", "1.0"),
            "ellipsoid" => RdWkt.Replace(
                "6377397.155", "6378137.0"),
            "unit" => RdWkt.Replace(
                "UNIT[\"Meter\",1.0]",
                "UNIT[\"Foot\",0.3048]"),
            "datum" => RdWkt.Replace(
                "D_Amersfoort", "D_Other"),
            "projection" => RdWkt.Replace(
                "Double_Stereographic", "Transverse_Mercator"),
            _ => throw new ArgumentOutOfRangeException(nameof(change))
        };

        File.WriteAllText(
            fixture.Component(".prj"), changedWkt);

        Assert.Throws<InvalidOperationException>(() =>
            new StedinConnector().ReadSample(
                fixture.ShapefilePath));
    }

    [Fact]
    public void CancelledReadIsStopped()
    {
        using var fixture = new Fixture();
        using var cancellation = new CancellationTokenSource();

        cancellation.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            new StedinConnector().ReadSample(
                fixture.ShapefilePath,
                cancellation.Token));
    }

    [Fact]
    public async Task CancelledSnapshotCalculationIsStopped()
    {
        using var fixture = new Fixture();
        using var cancellation = new CancellationTokenSource();

        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new StedinConnector().GetSnapshotIdAsync(
                fixture.ShapefilePath,
                cancellation.Token));
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string directory;

        public string ShapefilePath => Path.Combine(
            directory, "Middenspanningsverbindingen.shp");

        public Fixture()
        {
            directory = Path.Combine(
                Path.GetTempPath(),
                "NetUnify-Stedin-tests",
                Guid.NewGuid().ToString("N"));

            Directory.CreateDirectory(directory);

            var factory = NetTopologySuite.NtsGeometryServices.Instance
                .CreateGeometryFactory(srid: 28992);

            var features = Enumerable.Range(0, 4)
                .Select(index =>
                {
                    var line = factory.CreateLineString(
                    [
                        new Coordinate(100000 + index * 100, 450000),
                        new Coordinate(100050 + index * 100, 450100)
                    ]);

                    var geometry = factory.CreateMultiLineString(
                    [
                        line
                    ]);

                    var attributes = new AttributesTable
                    {
                        { "Id", "239753" },
                        { "Naam", $"Record {index + 1}" }
                    };

                    return new Feature(geometry, attributes);
                })
                .ToArray();

            Shapefile.WriteAllFeatures(
                features,
                ShapefilePath,
                projection: RdWkt,
                encoding: Encoding.UTF8);

            File.WriteAllText(Component(".cpg"), "UTF-8");
        }

        public string Component(string extension)
        {
            return Path.ChangeExtension(
                ShapefilePath, extension);
        }

        public void Dispose()
        {
            var testRoot = Path.GetFullPath(Path.Combine(
                Path.GetTempPath(),
                "NetUnify-Stedin-tests"));

            var target = Path.GetFullPath(directory);

            if (!target.StartsWith(
                    testRoot + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "De tijdelijke testmap ligt buiten de verwachte locatie.");
            }

            Directory.Delete(target, recursive: true);
        }
    }
}