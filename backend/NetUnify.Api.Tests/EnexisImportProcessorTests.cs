using System.Text.Json;
using NetTopologySuite.Geometries;
using NetUnify.Api.Models;
using NetUnify.Api.Services;

namespace NetUnify.Api.Tests;

public sealed class EnexisImportProcessorTests
{
    private static readonly Guid JobId =
        Guid.Parse("00000000-0000-0000-0000-000000000020");

    [Fact]
    public void ValidRecordPreservesMappingAndPaths()
    {
        var result = Process("""
        [
            {
                "attributes": {
                    "OBJECTID": 123,
                    "nominalvoltage": 20000,
                    "nominalvoltageuom": "V"
                },
                "geometry": {
                    "paths": [
                        [[252500,608250],[252600,608250]],
                        [[252550,608350],[252650,608350]]
                    ]
                }
            }
        ]
        """);

        var asset = Assert.Single(result.Assets);

        Assert.Equal(1, result.Read);
        Assert.Empty(result.Quarantine);
        Assert.NotEqual(Guid.Empty, asset.AssetId);
        Assert.Equal(JobId, asset.JobId);
        Assert.Equal("123", asset.SourceRecordId);
        Assert.Equal("Enexis", asset.Operator);
        Assert.Equal(
            "ProvincieGroningen/EnergieEnexis/2",
            asset.SourceDataset);
        Assert.Equal("electricity", asset.Discipline);
        Assert.Equal("cable", asset.AssetType);
        Assert.Equal("MV", asset.VoltageClass);
        Assert.Equal(20d, asset.VoltageKv);
        Assert.Null(asset.Material);
        Assert.Equal(28992, asset.Geometry.SRID);
        Assert.Equal(2, asset.Geometry.NumGeometries);

        var first = Assert.IsType<LineString>(
            asset.Geometry.GetGeometryN(0));
        var second = Assert.IsType<LineString>(
            asset.Geometry.GetGeometryN(1));

        Assert.Equal(2, first.NumPoints);
        Assert.Equal(2, second.NumPoints);
        Assert.Equal(252500d, first.GetCoordinateN(0).X);
        Assert.Equal(608250d, first.GetCoordinateN(0).Y);
        Assert.Equal(252600d, first.GetCoordinateN(1).X);
        Assert.Equal(252550d, second.GetCoordinateN(0).X);
        Assert.Equal(608350d, second.GetCoordinateN(0).Y);
        Assert.Equal(252650d, second.GetCoordinateN(1).X);
    }

    [Theory]
    [InlineData("20000", "\"V\"", 20d)]
    [InlineData("20", "\"kV\"", 20d)]
    [InlineData("null", "\"V\"", null)]
    [InlineData("20000", "null", null)]
    [InlineData("20000", "\"unknown\"", null)]
    [InlineData("-1", "\"V\"", null)]
    [InlineData("\"abc\"", "\"V\"", null)]
    [InlineData("1e400", "\"V\"", null)]
    public void VoltageIsConvertedOrRemainsUnknown(
        string voltageJson,
        string unitJson,
        double? expectedKv)
    {
        const string template = """
        [
            {
                "attributes": {
                    "OBJECTID": 1,
                    "nominalvoltage": __VOLTAGE__,
                    "nominalvoltageuom": __UNIT__
                },
                "geometry": {
                    "paths": [[[252500,608250],[252600,608250]]]
                }
            }
        ]
        """;

        var json = template
            .Replace("__VOLTAGE__", voltageJson)
            .Replace("__UNIT__", unitJson);

        var result = Process(json);
        var asset = Assert.Single(result.Assets);

        Assert.Equal(expectedKv, asset.VoltageKv);
        Assert.Equal("MV", asset.VoltageClass);
        Assert.Empty(result.Quarantine);
    }

    [Theory]
    [InlineData(
        """{"attributes":{}}""",
        "SOURCE_ID_MISSING")]
    [InlineData(
        """{"attributes":{"OBJECTID":null}}""",
        "SOURCE_ID_MISSING")]
    [InlineData(
        """{"attributes":{"OBJECTID":"abc"}}""",
        "SOURCE_ID_INVALID")]
    [InlineData(
        """{"attributes":{"OBJECTID":1}}""",
        "GEOMETRY_PATHS_MISSING")]
    [InlineData(
        """{"attributes":{"OBJECTID":1},"geometry":{"paths":[]}}""",
        "GEOMETRY_PATHS_MISSING")]
    [InlineData(
        """{"attributes":{"OBJECTID":1},"geometry":{"paths":[[[1,2]]]}}""",
        "GEOMETRY_PATH_TOO_SHORT")]
    public void InvalidRecordGoesToQuarantine(
        string feature,
        string expectedCode)
    {
        var result = Process("[" + feature + "]");

        Assert.Equal(1, result.Read);
        Assert.Empty(result.Assets);

        var error = Assert.Single(result.Quarantine);

        Assert.Equal(JobId, error.JobId);
        Assert.Equal(1, error.RecordNumber);
        Assert.Equal(expectedCode, error.ReasonCode);
    }

    [Fact]
    public void AllDuplicateIdsAreRejectedBeforeGeometryMapping()
    {
        var result = Process("""
        [
            {
                "attributes": { "OBJECTID": 7 },
                "geometry": {
                    "paths": [[[252500,608250],[252600,608250]]]
                }
            },
            {
                "attributes": { "OBJECTID": 7 },
                "geometry": { "paths": [] }
            },
            {
                "attributes": { "OBJECTID": 8 },
                "geometry": {
                    "paths": [[[252550,608350],[252650,608350]]]
                }
            }
        ]
        """);

        Assert.Equal(3, result.Read);
        Assert.Equal("8", Assert.Single(result.Assets).SourceRecordId);
        Assert.Equal(2, result.Quarantine.Count);

        Assert.All(result.Quarantine, error =>
        {
            Assert.Equal("7", error.SourceRecordId);
            Assert.Equal("SOURCE_ID_DUPLICATE", error.ReasonCode);
        });

        Assert.Equal(
            new[] { 1, 2 },
            result.Quarantine.Select(error => error.RecordNumber).ToArray());
    }

    [Fact]
    public void EmptySelectionHasZeroCounts()
    {
        var result = Process("[]");

        Assert.Equal(0, result.Read);
        Assert.Empty(result.Assets);
        Assert.Empty(result.Quarantine);
    }

    [Fact]
    public void FullGeometryOutsideTheSelectionBboxIsPreserved()
    {
        var result = Process("""
        [
            {
                "attributes": { "OBJECTID": 10 },
                "geometry": {
                    "paths": [[[252450,608350],[252750,608350]]]
                }
            }
        ]
        """);

        var asset = Assert.Single(result.Assets);
        var line = Assert.IsType<LineString>(
            asset.Geometry.GetGeometryN(0));

        Assert.Empty(result.Quarantine);
        Assert.Equal(252450d, line.GetCoordinateN(0).X);
        Assert.Equal(252750d, line.GetCoordinateN(1).X);
        Assert.Equal(300d, line.Length);
    }

    private static ImportResult Process(string json)
    {
        using var document = JsonDocument.Parse(json);

        var result = EnexisImportProcessor.Process(
            document.RootElement, JobId);

        Assert.Equal(JobId, result.JobId);
        Assert.Equal("enexis-mv-v1", result.MappingVersion);
        Assert.Equal(
            result.Read,
            result.Assets.Count + result.Quarantine.Count);

        return result;
    }
}