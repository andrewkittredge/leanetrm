using System.Text.Json.Serialization;

namespace OpenEtrm.Api;

// Discovery names a retained frame; its dense pricing pins stay in the session.
internal sealed record PpaFrameChoice(Guid Id, string Name, DateTimeOffset At, DateOnly BusinessDate,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ContextId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? OriginCloseId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FrameClose? Close,
    CatalogueSource? PpaBundle);
