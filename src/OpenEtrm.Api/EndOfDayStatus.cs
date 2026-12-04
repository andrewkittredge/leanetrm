using System.Text.Json;
using System.Text.Json.Serialization;
using Npgsql;

namespace OpenEtrm.Api;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record EndOfDayRequest([property: JsonRequired] DateOnly BusinessDate, [property: JsonRequired] int Page);

internal static class EndOfDayStatus
{
    internal static async Task<JsonElement> Read(NpgsqlConnection connection, PreviewDatabase database, EndOfDayRequest request, CancellationToken ct)
    {
        var result = await ModelProviders.Read(connection, "SELECT automation.end_of_day_status($1,$2,$3)::text",
            [database.Manifest.CatalogId, request.BusinessDate, request.Page], ct);
        database.RegisterCommitAdmission(connection, new Admission(database.Manifest.CatalogId, result.GetProperty("authorityUntil").GetDateTimeOffset()));
        return result;
    }

    private sealed record Admission(Guid Catalog, DateTimeOffset OriginalDeadline) : ICommitAdmission
    {
        public async Task RequireCommit(NpgsqlConnection connection, CancellationToken ct)
        {
            await using var command = ScheduleStore.Command(connection,
                "SELECT automation.require_end_of_day_authority($1,$2)", Catalog, OriginalDeadline);
            await command.ExecuteNonQueryAsync(ct);
        }
    }
}
