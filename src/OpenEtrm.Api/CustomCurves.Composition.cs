using System.Text.Json.Serialization;
using OpenEtrm.MarketData.CustomCurves;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CustomCurveCompositionRequest([property: JsonRequired] RecipeCompositionRequest Composition, [property: JsonRequired] Guid SnapshotId);

public static partial class CustomCurves
{
    sealed record CompositionInputDescription(string Weight, string Name, PublishedRecipeReference Source);
    sealed record CompositionDescription(string Lead, CompositionInputDescription[] Inputs, string Tail)
    {
        public string OriginalText() => Lead + string.Join("; ", Inputs.Select(i => $"{i.Weight} × {i.Name} (v{i.Source.Version})")) + Tail;
    }
    static CompositionDescription DescribeComposition(RecipeCompositionRequest request, IReadOnlyDictionary<(Guid, int), CustomCurveVersion> versions)
    {
        var inputs = request.Inputs.Select(i => new CompositionInputDescription(i.Weight, versions[(i.Source.CurveId, i.Source.Version)].Definition.Name, i.Source)).ToArray();
        return new(request.Aggregation == RecipeEngine.WeightedMean ? "Weighted average of " : "Weighted sum of ", inputs,
            ". Match exact delivery periods, with one value per period in every curve. All dependencies remain connected.");
    }
}
