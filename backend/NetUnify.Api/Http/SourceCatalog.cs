using NetUnify.Api.Execution;
using NetUnify.Api.Persistence;

namespace NetUnify.Api.Http;

public sealed class SourceCatalog(ImportWorkerOptions options)
{
    public object Response() => new
    {
        items = ImportSourceProfile.All.Select(p =>
        {
            var available = p.Operator != "Stedin" || ComponentsPresent();
            return new
            {
                sourceProfile = p.Key, p.Operator, p.Dataset, p.Discipline, p.MappingVersion,
                selection = JobResponses.Selection(p.SelectionJson),
                preservesFullGeometry = true,
                areaSelection = p.AreaSelection,
                areaLimits = p.AreaSelection
                    ? new { maxAreaKm2 = RdArea.MaxAreaKm2, maxRecords = RdArea.MaxRecords }
                    : null,
                available, unavailableReason = available ? null : "SOURCE_FILES_MISSING",
                attribution = p.Operator switch
                {
                    "Liander" => new { name = "Liander open data", url = "https://www.liander.nl/over-ons/open-data" },
                    "Enexis" => new { name = "Enexis via provincie Groningen", url = "https://geoservices.provinciegroningen.nl/server/rest/services/BasisdataExtern/EnergieEnexis/MapServer/2" },
                    _ => new { name = "Stedin open liggingsdata", url = "https://www.stedin.net/zakelijk/open-data/liggingsdata-kabels-en-leidingen" }
                }
            };
        }).ToArray()
    };

    private bool ComponentsPresent() => !string.IsNullOrWhiteSpace(options.StedinShapefilePath)
        && new[] { ".shp", ".shx", ".dbf", ".prj", ".cpg" }
            .All(extension => File.Exists(Path.ChangeExtension(options.StedinShapefilePath, extension)));
}
