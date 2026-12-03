using System.Collections.Immutable;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using Npgsql;
using OpenEtrm.MarketData;
using OpenEtrm.MarketData.Trading;

namespace OpenEtrm.Api;

internal sealed partial class RetainedScheduleStore
{
    // The retained programs and schedules of a report's instruments, read together (migration 0470): each membership's
    // authority is evaluated once by the read and once by RequireAuthority, never once for every schedule part. Null when
    // the set read fails, as for an instrument the reader may not see: the caller then reads each instrument on its own,
    // as before, so the same instrument's refusal is the one it reports.
    internal async Task<InstrumentBatch?> LoadBatch(NpgsqlConnection connection,IReadOnlyList<Guid> instruments,
        Guid? context,DateTimeOffset? asOf,CancellationToken cancellation)
    {
        const string savepoint="retained_program_batch";
        var batch=new InstrumentBatch(this,context,asOf);
        await Execute(connection,"SAVEPOINT "+savepoint,cancellation);
        try
        {
            foreach(var chunk in instruments.Chunk(InstrumentBatch.Size))
            {
                await using var query=ScheduleStore.Command(connection,"SELECT * FROM security.read_instruments_side_programs($1,$2,$3,$4)",
                    Catalog,chunk,(object?)context??DBNull.Value,(object?)asOf??DBNull.Value);
                await using var reader=await query.ExecuteReaderAsync(cancellation);
                while(await reader.ReadAsync(cancellation))batch.Add(reader,cancellation);
            }
        }
        // Cancellation, a statement timeout or a lost session ends the read; any other error hands it to the instrument reads.
        catch(PostgresException error)when(!cancellation.IsCancellationRequested&&error.Severity is not("FATAL" or "PANIC")&&error.SqlState!="57014")
        {
            await Execute(connection,"ROLLBACK TO SAVEPOINT "+savepoint,cancellation);
            await Execute(connection,"RELEASE SAVEPOINT "+savepoint,cancellation);
            return null;
        }
        await Execute(connection,"RELEASE SAVEPOINT "+savepoint,cancellation);
        return batch;
    }
    private static async Task Execute(NpgsqlConnection connection,string sql,CancellationToken ct)
    {await using var command=ScheduleStore.Command(connection,sql);await command.ExecuteNonQueryAsync(ct);}
    private static MarketDataException Rebooking(string code)=>new(code,"The booked instrument has no supported complete retained schedule and must be rebooked.");

    // Each instrument is reported when its caller asks for it, in the caller's order, and fails as LoadPrograms and Load
    // would for it alone. Programs decode as they are read, but a program's failure is reported at its instrument's turn;
    // schedule content decodes at that turn.
    internal sealed class InstrumentBatch(RetainedScheduleStore store,Guid? context,DateTimeOffset? asOf)
    {
        internal const int Size=64;
        private sealed class Read
        {
            internal string? Refusal;
            internal ExceptionDispatchInfo? Failure;
            internal readonly List<RetainedSideProgram> Programs=[];
        }
        private readonly Dictionary<Guid,Read> reads=[];
        // Content the batch carried, until it is decoded; a schedule it did not carry is read by its typed parts.
        private readonly Dictionary<Guid,string> documents=[];
        private readonly Dictionary<Guid,ScheduleDefinition> schedules=[];
        private readonly List<(Guid Instrument,int Members)> loaded=[];

        internal void Add(NpgsqlDataReader reader,CancellationToken cancellation)
        {
            var instrument=reader.GetGuid(0);
            if(!reads.TryGetValue(instrument,out var read))reads.Add(instrument,read=new());
            if(!reader.IsDBNull(1)){read.Refusal=reader.GetString(1);return;}
            if(!reader.IsDBNull(14))documents.TryAdd(reader.GetGuid(3),reader.GetString(14));
            if(read.Failure is not null)return;
            try{read.Programs.Add(ReadProgram(reader,2,read.Programs.Count));}
            catch(Exception error)when(error is not OperationCanceledException){read.Failure=ExceptionDispatchInfo.Capture(error);}
            cancellation.ThrowIfCancellationRequested();
        }

        // The instrument's programs, or the refusal its own read would have raised.
        internal ImmutableArray<RetainedSideProgram> Programs(Guid instrument)
        {
            if(!reads.TryGetValue(instrument,out var read))throw Error("The retained program batch omits a requested instrument.");
            if(read.Refusal is {} code)throw Rebooking(code);
            read.Failure?.Throw();
            if(read.Programs.Count==0)throw MissingPrograms();
            loaded.Add((instrument,read.Programs.Count));
            return [..read.Programs];
        }

        // The instrument's schedules by side, as Load returns them, after its programs.
        internal async Task<ImmutableDictionary<Guid,ScheduleDefinition>> Schedules(NpgsqlConnection connection,Guid instrument,CancellationToken cancellation)
        {
            Task Current(Func<NpgsqlConnection,CancellationToken,Task> work)=>work(connection,cancellation);
            var result=ImmutableDictionary.CreateBuilder<Guid,ScheduleDefinition>();
            var retainedIds=new Dictionary<Guid,Guid>();
            foreach(var program in reads[instrument].Programs)
            {
                var actual=program.SideId;var schedule=program.ScheduleId;
                if(retainedIds.TryGetValue(actual,out var prior))
                {
                    if(prior!=schedule)throw Error("One retained side cannot select conflicting schedule definitions within an instrument.");
                    continue;
                }
                retainedIds.Add(actual,schedule);
                if(!schedules.TryGetValue(schedule,out var definition))
                {
                    if(documents.TryGetValue(schedule,out var text))
                    {
                        using var document=JsonDocument.Parse(text);
                        definition=ReadContent(actual,document.RootElement,cancellation);
                        documents.Remove(schedule);
                    }
                    else definition=await store.LoadContent(Current,schedule,actual,null,instrument,context,asOf,cancellation);
                    schedules.Add(schedule,definition);
                }
                result.Add(actual,definition.SideId==actual?definition:definition.WithSideId(actual));
            }
            return result.ToImmutable();
        }

        // After the last instrument is decoded and before any of it is published: one recheck of every instrument read.
        internal Task RequireAuthority(NpgsqlConnection connection,CancellationToken cancellation)=>
            store.RequireProgramAuthority(connection,loaded,context,asOf,cancellation);
    }
}
