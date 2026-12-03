using System.Collections.Immutable;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

internal sealed record RetainedSideProgram(int Slot,Guid SideId,Guid ScheduleId,BookedSideProgramIdentity Identity,BookedSideProgram Program);

// An instrument whose authority recheck finds a different executable membership set than its read returned.
internal sealed class RetainedMembershipChangedException(Guid instrument)
    :MarketDataException("side_schedule_definition","The executable membership set changed during its authorized read.")
{
    internal Guid Instrument{get;}=instrument;
}

internal sealed partial class RetainedScheduleStore
{
    // This adapter takes no Side, definition or parameter source. The authorized
    // read supplies the complete published instructions and their trusted identity.
    internal async Task<ImmutableArray<RetainedSideProgram>> LoadPrograms(NpgsqlConnection connection,Guid instrument,
        Guid? context,DateTimeOffset? asOf,CancellationToken cancellation,bool recoverMissing=false)
    {
        var result=ImmutableArray.CreateBuilder<RetainedSideProgram>();
        await using var query=ScheduleStore.Command(connection,
            "SELECT * FROM security.read_instrument_side_programs($1,$2,$3,$4)",Catalog,instrument,
            (object?)context??DBNull.Value,(object?)asOf??DBNull.Value);
        await ReadArtifact(connection,async()=>
        {
            await using var reader=await query.ExecuteReaderAsync(cancellation);
            while(await reader.ReadAsync(cancellation))
            {
                cancellation.ThrowIfCancellationRequested();
                result.Add(ReadProgram(reader,0,result.Count));
            }
            return true;
        },recoverMissing,cancellation);
        if(result.Count==0)throw MissingPrograms();
        // Deserialization can outlast a source grant's expiry. Recheck the same
        // membership/source authority after consuming the protected byte columns.
        await RequireProgramAuthority(connection,instrument,context,asOf,result.Count,cancellation);
        cancellation.ThrowIfCancellationRequested();return result.ToImmutable();
    }
    private static MarketDataException MissingPrograms()=>new("side_schedule_missing","The booked instrument has no executable schedules and must be rebooked.");
    // One program row of read_instrument_side_programs, whose columns start at the given ordinal, as the next slot.
    private static RetainedSideProgram ReadProgram(NpgsqlDataReader reader,int first,int slot)
    {
        if(reader.GetString(first+3)!=BookedSideProgram.CurrentVersion||reader.GetString(first+10)!=ScheduleDefinition.CurrentSchema||
            reader.GetString(first+11)!=ScheduleDefinition.CurrentGenerator)
            throw new MarketDataException("side_schedule_unsupported","The retained executable schedule uses an unsupported version and must be rebooked.");
        var identity=new BookedSideProgramIdentity(reader.GetString(first+5),reader.GetString(first+6),reader.GetString(first+7),reader.GetString(first+8),reader.GetString(first+9));
        var program=BookedSideProgram.Read(reader.GetFieldValue<byte[]>(first+4),identity);
        if(reader.GetInt32(first+2)!=slot)throw Error("The executable schedules require complete ordered instrument memberships.");
        return new(slot,reader.GetGuid(first),reader.GetGuid(first+1),identity,program);
    }
    // Consumers that await further protected labels/inputs recheck the same exact
    // booked closure after those waits, before publishing their projection.
    internal Task RequireProgramAuthority(NpgsqlConnection connection,Guid instrument,Guid? context,DateTimeOffset? asOf,int count,CancellationToken cancellation)=>
        RequireProgramAuthority(connection,[(instrument,count)],context,asOf,cancellation);
    // The same recheck for several instruments in one read, in their order: the first whose membership set changed refuses.
    internal async Task RequireProgramAuthority(NpgsqlConnection connection,IReadOnlyList<(Guid Instrument,int Members)> instruments,
        Guid? context,DateTimeOffset? asOf,CancellationToken cancellation)
    {
        if(instruments.Count==0)return;
        await using var authority=ScheduleStore.Command(connection,
            "SELECT (SELECT count(*) FROM security.read_instrument_side_schedule_headers($1,u.id,$3,$4)) FROM unnest($2::uuid[]) WITH ORDINALITY u(id,n) ORDER BY u.n",
            Catalog,instruments.Select(item=>item.Instrument).ToArray(),(object?)context??DBNull.Value,(object?)asOf??DBNull.Value);
        var counts=new List<long>(instruments.Count);
        await using(var reader=await authority.ExecuteReaderAsync(cancellation))
            while(await reader.ReadAsync(cancellation))counts.Add(reader.GetInt64(0));
        if(counts.Count!=instruments.Count)throw Error("The executable membership set changed during its authorized read.");
        for(var n=0;n<instruments.Count;n++)
            if(counts[n]!=instruments[n].Members)throw new RetainedMembershipChangedException(instruments[n].Instrument);
        foreach(var (instrument,members) in instruments)AsyncReadVisibility.Instrument(Catalog,instrument,context,asOf,members);
    }
}
