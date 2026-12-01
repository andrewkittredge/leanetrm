using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Physical;
using OpenEtrm.MarketData.Trading;
using OpenEtrm.Shared.Numerics;

namespace OpenEtrm.Api;

// What a facility's directory row and its drawings state. Every figure is the native fact or the assessor's exact result;
// the page draws them and decides nothing from them.
public sealed partial class StorageFacilityStore
{
    // The displayed fill is the closing level's place in the inventory range, rounded once, half to even, to one decimal
    // of a percent. It is for display only: no limit, plan or breach is judged from it.
    internal const string FillPolicy = "storage_fill_percent_half_even_1_v1";

    // A rule version: its definition row and its ratchet bands.
    private readonly record struct RuleBundle(JsonElement Version, JsonElement Ratchets);

    internal sealed record PointLabel(string Value, string Label);
    internal sealed record DisplayLabels(string QuantityName, string Unit, string Basis, ImmutableArray<PointLabel> Points);

    // Read names only after the native facility read has authorized its exact retained references.
    // A quantity specification is an identity, not a unit symbol; never derive one from its code.
    private static async Task<DisplayLabels> Labels(NpgsqlConnection c, JsonElement facts, StorageFacilityAssessmentRead? measured, CancellationToken ct)
    {
        var version = measured?.Assessment is { } assessment ? Pinned(facts, assessment.RulesVersion).Version : Current(facts).Version;
        var quantity = await PreviewDatabase.Rows(c, """
            SELECT jsonb_build_object('name',co.name,'unit',u.symbol,'basis',q.basis_code)::text
            FROM ref_data.quantity_specifications q
            JOIN ref_data.commodities co ON(co.catalog_id,co.revision_id,co.code)=(q.catalog_id,q.revision_id,q.commodity_code)
            JOIN ref_data.units u ON(u.catalog_id,u.revision_id,u.code)=(q.catalog_id,q.revision_id,q.unit_code)
            WHERE(q.catalog_id,q.revision_id,q.code)=($1,$2,$3)
            """, [version.Id("reference_catalog_id"), version.Id("reference_revision_id"), version.Text("quantity_code")], ct);
        var points = await PreviewDatabase.Rows(c, """
            SELECT DISTINCT jsonb_build_object('value',jsonb_build_array(p.reference_catalog_id,p.reference_revision_id,p.pipeline_code,p.point_code)::text,
                'label',pipeline.name||' / '||point.name)::text
            FROM jsonb_to_recordset($1::jsonb) p(reference_catalog_id uuid,reference_revision_id uuid,pipeline_code text,point_code text)
            LEFT JOIN ref_data.locations pipeline ON(pipeline.catalog_id,pipeline.revision_id,pipeline.code)=(p.reference_catalog_id,p.reference_revision_id,p.pipeline_code)
            LEFT JOIN ref_data.locations point ON(point.catalog_id,point.revision_id,point.code)=(p.reference_catalog_id,p.reference_revision_id,p.point_code)
            ORDER BY 1
            """, [facts.GetProperty("ports").GetRawText()], ct);
        if (quantity.Length != 1 || string.IsNullOrWhiteSpace(quantity[0].OptionalText("name")) || string.IsNullOrWhiteSpace(quantity[0].OptionalText("unit")) || string.IsNullOrWhiteSpace(quantity[0].OptionalText("basis")) || points.Any(p => string.IsNullOrWhiteSpace(p.OptionalText("label"))))
            throw new MarketDataException("storage_facility_source", "The facility requires names and a declared unit from its exact retained references.");
        return new(quantity[0].Text("name"), quantity[0].Text("unit"), quantity[0].Text("basis"), [.. points.Select(p => new PointLabel(p.Text("value"), p.Text("label")))]);
    }

    internal static object Summary(JsonElement facts, StorageFacilityAssessmentRead? measured, DisplayLabels labels)
    {
        var assessment = measured?.Assessment;
        // A measured closing level is stated against the range it was judged under, never a later definition's.
        var rules = assessment is null ? Current(facts) : Pinned(facts, assessment.RulesVersion); var unit = Unit(rules.Version);
        var closing = assessment?.ClosingLevel is { } level ? Ratio(level) : (SignedRatio?)null;
        var minimum = Plain(rules.Version.Text("minimum")); var maximum = Plain(rules.Version.Text("maximum"));
        return new
        {
            quantity = rules.Version.Text("quantity_code"),
            quantityName = labels.QuantityName,
            unit = labels.Unit,
            basis = labels.Basis,
            pointLabels = labels.Points,
            minimum = Exact(minimum, unit),
            maximum = Exact(maximum, unit),
            rulesRevision = rules.Version.GetProperty("revision").GetInt32(),
            points = facts.GetProperty("ports").EnumerateArray().Select(p => p.Text("pipeline_code") + " / " + p.Text("point_code")).Distinct().Order(StringComparer.Ordinal).ToArray(),
            assessment = assessment is null ? "unassessed" : assessment.Constraint switch
            {
                FacilityConstraintState.WithinLimit => "within_limit",
                FacilityConstraintState.Breached => "breached",
                _ => "unassessed"
            },
            breaches = assessment?.Intervals.Count(i => !i.Violations.IsEmpty) ?? 0,
            closing = closing is { } c ? Exact(c, unit) : null,
            headroom = closing is { } h ? Exact(maximum - h, unit) : null,
            fillPercent = closing is { } f ? ((f - minimum) * new SignedRatio(100, 1) * Inverse(maximum - minimum)).Format(1, MidpointRounding.ToEven) : null,
            fillPolicy = FillPolicy,
            measuredThrough = closing is null ? null : LifecycleNative.Instant(assessment!.Through),
            plan = facts.GetProperty("plan").ValueKind == JsonValueKind.Null ? "none" : facts.GetProperty("requiresReassessment").GetBoolean() ? "reassessment_required" : "chosen",
            source = facts.GetProperty("linkedSourceCorrection").GetBoolean() ? "reconciliation_required" : "exact",
            reason = measured?.UnavailableReason
        };
    }

    internal static object Drawing(JsonElement facts, StorageFacilityAssessmentRead? measured)
    {
        var assessment = measured?.Assessment;
        var governing = assessment is null ? Current(facts) : Pinned(facts, assessment.RulesVersion);
        var plan = facts.GetProperty("planAssessment");
        var planned = plan.ValueKind == JsonValueKind.Object ? Pinned(facts, plan.Id("rulesVersion")) : (RuleBundle?)null;
        return new
        {
            quantity = governing.Version.Text("quantity_code"),
            ratchets = new { rulesRevision = governing.Version.GetProperty("revision").GetInt32(), bands = Bands(governing) },
            measured = assessment is null || assessment.Intervals.IsEmpty ? null : new
            {
                from = LifecycleNative.Instant(assessment.From),
                through = LifecycleNative.Instant(assessment.Through),
                rulesRevision = governing.Version.GetProperty("revision").GetInt32(),
                minimum = Range(governing, "minimum"),
                maximum = Range(governing, "maximum"),
                edges = Edges(governing),
                intervals = assessment.Intervals.Select(i => new
                {
                    from = LifecycleNative.Instant(i.From),
                    through = LifecycleNative.Instant(i.To),
                    opening = i.Opening.ToExactString(),
                    closing = i.Closing.ToExactString(),
                    injectionPerHour = i.InjectionPerHour.ToExactString(),
                    withdrawalPerHour = i.WithdrawalPerHour.ToExactString(),
                    violations = i.Violations.ToArray(),
                    breach = i.Violations.IsEmpty ? null : Breaches(i.Violations)
                }).ToArray()
            },
            plan = planned is not { } p ? null : new
            {
                from = plan.Text("from"),
                through = plan.Text("through"),
                rulesRevision = p.Version.GetProperty("revision").GetInt32(),
                minimum = Range(p, "minimum"),
                maximum = Range(p, "maximum"),
                edges = Edges(p),
                intervals = plan.GetProperty("intervals").EnumerateArray().Select(i => new
                {
                    from = i.Text("from"),
                    through = i.Text("through"),
                    opening = Witnessed(i, "opening", Unit(p.Version)),
                    closing = Witnessed(i, "closing", Unit(p.Version)),
                    injectionPerHour = Witnessed(i, "injectionPerHour", Unit(p.Version)),
                    withdrawalPerHour = Witnessed(i, "withdrawalPerHour", Unit(p.Version))
                }).ToArray()
            }
        };
    }

    private static RuleBundle Current(JsonElement facts) => new(facts.GetProperty("version"), facts.GetProperty("ratchets"));
    private static RuleBundle Pinned(JsonElement facts, Guid version)
    {
        foreach (var bundle in facts.GetProperty("versionBundles").EnumerateArray())
            if (bundle.GetProperty("version").Id("id") == version) return new(bundle.GetProperty("version"), bundle.GetProperty("ratchets"));
        throw new MarketDataException("storage_facility_source", "Retain the exact physical rule version this assessment was judged under.");
    }
    private static object[] Bands(RuleBundle rules) => rules.Ratchets.EnumerateArray().Select(b => (object)new
    {
        lower = b.Text("lower"),
        upper = b.Text("upper"),
        injectionPerHour = b.Text("injectionPerHour"),
        withdrawalPerHour = b.Text("withdrawalPerHour")
    }).ToArray();
    private static string[] Edges(RuleBundle rules) => rules.Ratchets.EnumerateArray().Select(b => b.Text("upper")).ToArray();
    private static string Range(RuleBundle rules, string bound) => Exact(Plain(rules.Version.Text(bound)), Unit(rules.Version));

    private static SignedRatio Ratio(ExactQuantity value) => new(BigInteger.Parse(value.Numerator, CultureInfo.InvariantCulture), BigInteger.Parse(value.Denominator, CultureInfo.InvariantCulture));
    private static SignedRatio Inverse(SignedRatio value) => new(value.Denominator, value.Numerator);
    private static SignedRatio Plain(string text) => SignedRatio.TryParse(text, out var value) ? value :
        throw new MarketDataException("storage_facility_source", "A facility's inventory range must be an exact decimal.");
    private static ReferenceKey Unit(JsonElement version) => new(new(version.Id("reference_catalog_id"), version.Id("reference_revision_id")), version.Text("quantity_code"));
    private static string Exact(SignedRatio value, ReferenceKey unit) => ExactQuantity.FromRatio(value, unit).ToExactString();
    private static string Witnessed(JsonElement interval, string name, ReferenceKey unit)
    {
        var value = interval.GetProperty(name);
        return Exact(new(BigInteger.Parse(value.Text("n"), CultureInfo.InvariantCulture), BigInteger.Parse(value.Text("d"), CultureInfo.InvariantCulture)), unit);
    }
}
