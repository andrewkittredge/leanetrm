using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Npgsql;
using OpenEtrm.MarketData;

namespace OpenEtrm.Api;

// Names belong to response presentation. These rows never replace calculation references.
internal sealed class IndexDisplayNames(ImmutableDictionary<ReferenceKey, IndexDisplayNames.Labels> labels)
{
    internal sealed record Labels(string Name, string CommodityName, string LocationName);
    internal Labels this[ReferenceKey key] => labels.TryGetValue(key, out var value) ? value :
        throw new MarketDataException("reference_display", "The selected index's display details are unavailable.");
    internal string Name(ReferenceRevision source, string code) => this[new(source, code)].Name;
    internal Dictionary<string, JsonElement> Present(JsonElement row, ReferenceKey key, string field = "name")
    {
        var shown = row.EnumerateObject().ToDictionary(property => property.Name, property => property.Value);
        shown[field] = JsonSerializer.SerializeToElement(this[key].Name);
        return shown;
    }
    internal static IEnumerable<ReferenceKey> Keys(PreviewData data) =>
        data.References["price_index_definitions"].Select(row => new ReferenceKey(data.ReferenceRevision, row.Text("code")));

    // Older catalogs have no authored name. Format their identifier only for display;
    // never persist this compatibility label or use it to identify an index.
    internal static string Label(string? name, string code) => name ?? CultureInfo.InvariantCulture.TextInfo.ToTitleCase(code.Replace('_', ' '));

    internal static async Task<IndexDisplayNames> Read(NpgsqlConnection connection, IEnumerable<ReferenceKey> keys, CancellationToken ct)
    {
        var result = ImmutableDictionary.CreateBuilder<ReferenceKey, Labels>();
        foreach (var group in keys.Distinct().GroupBy(key => key.Revision))
        {
            var source = group.Key; var codes = group.Select(key => key.Code).ToArray();
            var rows = await PreviewDatabase.Rows(connection, """
SELECT row_to_json(r)::text FROM (
 SELECT i.code,i.name,i.commodity_code,c.name commodity_name,i.location_code,l.name location_name
 FROM ref_data.price_index_definitions i
 JOIN ref_data.commodities c ON(c.catalog_id,c.revision_id,c.code)=(i.catalog_id,i.revision_id,i.commodity_code)
 JOIN ref_data.locations l ON(l.catalog_id,l.revision_id,l.code)=(i.catalog_id,i.revision_id,i.location_code)
 WHERE i.catalog_id=$1 AND i.revision_id=$2 AND i.code=ANY($3::text[]))r
""", [source.CatalogId, source.RevisionId, codes], ct);
            if (rows.Length != codes.Length) throw new MarketDataException("reference_display", "An exact index reference is unavailable.");
            var display = await ReferenceEditors.Display(connection, source, ct);
            if (display is not null && display.SourceRevision != source)
                throw new MarketDataException("reference_display", "The reference display source is inconsistent.");
            string Shown(string table, string code, string? original)
            {
                var overlay = display?.References.GetValueOrDefault(table, []).SingleOrDefault(row => row.Text("code") == code) ?? default;
                return Label(overlay.ValueKind == JsonValueKind.Undefined ? original : overlay.OptionalText("name"), code);
            }
            foreach (var row in rows) result.Add(new(source, row.Text("code")), new(
                Shown("price_index_definitions", row.Text("code"), row.OptionalText("name")),
                Shown("commodities", row.Text("commodity_code"), row.Text("commodity_name")),
                Shown("locations", row.Text("location_code"), row.Text("location_name"))));
        }
        return new(result.ToImmutable());
    }
}
