using OpenEtrm.Shared.Calculation;
using OpenEtrm.Shared.Numerics;
using OpenEtrm.MarketData.Trading;
using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using OpenEtrm.MarketData.CustomCurves;

namespace OpenEtrm.MarketData.Calculation;

public sealed record VolatilityShift(Guid InputId,ExactDecimal Size,string Convention)
{
    public const string ParentAdditive="absolute_annualized_volatility_parent_additive_v1";
    public const string ParentMultiplicative="relative_annualized_volatility_parent_multiplicative_v1";
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool ParallelSurface{get;init;}
}

public enum CurveShockCoordinate { MarketQuote=1, ComputedOutput }
public abstract record CurveShockTarget(CurveKey Curve);
public sealed record ParallelCurveTarget(CurveKey Curve) : CurveShockTarget(Curve);
public sealed record ContractCurveTarget(CurveKey Curve,ContractKey Contract) : CurveShockTarget(Curve);
public sealed record PointCurveTarget(CurveKey Curve,ImmutableArray<Guid> Points) : CurveShockTarget(Curve);
public sealed record DeliveryBucketCurveTarget(CurveKey Curve,DateOnly From,DateOnly To,string Convention) : CurveShockTarget(Curve)
{
    public const string WholeDelivery="whole_point_delivery_contained_half_open_v1";
}
public sealed record CurveShift(CurveShockCoordinate Coordinate,CurveShockTarget Target,PriceUnit Unit,ExactDecimal Size,string Convention)
{
    public const string ParentAdditive="absolute_curve_coordinate_parent_additive_v1";
}
public sealed record ResolvedCurveShift(CurveShockCoordinate Coordinate,CurvePointKey Point,int Node,PriceUnit Unit,
    ExactDecimal Size,InputKey? Input,ObservationKey? Observation);

// A market scenario owns only its overlays and completed changed results. The
// immutable graph, exact context, definitions and target indexes are shared.
public sealed class ConnectedScenario
{
    private const string IdentityVersion="valuation_input_scenario_v2";
    private static readonly ExactDecimal NegativeOne=ExactDecimal.Parse("-1");
    private readonly GraphSession<ExactUnitPrice> session;
    private readonly TargetIndex targets;
    private readonly bool hasVolatilityShifts;
    public ConnectedCurvePlan Plan{get;}
    public string Id{get;}
    public string? ParentId{get;}
    internal ConnectedScenario? Parent{get;}
    public int Depth=>Parent is null?0:Parent.Depth+1;
    public ClockChange? Clock {get;}
    public ImmutableArray<VolatilityShift> VolatilityShifts{get;}
    public string? VolatilityDynamics{get;}
    internal bool HasVolatilityShifts=>hasVolatilityShifts;
    public ExactDecimal VolatilityOffset(Guid id)
    {
        if(VolatilityDynamics==Options.VolSurfaceDynamics.StickyMoneynessModel)
            throw Error("scenario_volatility","Use ApplyVolatility when sticky-moneyness volatility dynamics is active.");
        if(VolatilityShifts.Any(v=>v.ParallelSurface||v.Convention!=VolatilityShift.ParentAdditive))
            throw Error("scenario_volatility","Use ApplyVolatility when multiplicative or parallel-surface volatility shifts are present.");
        return (Parent?.VolatilityOffset(id)??default)+
            VolatilityShifts.Where(v=>v.InputId==id).Aggregate(default(ExactDecimal),(sum,v)=>sum+v.Size);
    }
    // Applies sticky-moneyness smooth smile transport (when selected) followed by all matching direct and parallel-surface
    // volatility shifts sequentially from root to leaf in exact rational arithmetic without intermediate rounding.
    public SignedRatio ApplyVolatility(VolatilityInput input)=>ApplyVolatility(input,null);
    internal SignedRatio ApplyVolatility(VolatilityInput input,Func<CurveRequest,ExactUnitPrice>? price)
    {
        ArgumentNullException.ThrowIfNull(input);
        SignedRatio value;
        if(VolatilityDynamics==Options.VolSurfaceDynamics.StickyMoneynessModel)
        {
            var transport=Options.VolSurfaceTransport.RequireStickyMoneyness(input.Transport);
            if(price is null)
                throw Error("instrument_context","Sticky-moneyness volatility evaluation requires the active scenario price resolver.");
            var scenarioFutures=Options.LatticeDecimal.From(price(transport.Underlying).ToUnitPriceExact().Value);
            value=Options.VolSurfaceTransport.TransportVolatility(input,scenarioFutures);
        }
        else value=input.Ratio;
        if(!hasVolatilityShifts)return value;
        var chain=new List<ConnectedScenario>(Depth);
        for(var current=this;current is not null&&current.hasVolatilityShifts;current=current.Parent)
            if(!current.VolatilityShifts.IsEmpty)chain.Add(current);
        var basePositive=value.Numerator.Sign>0;
        for(var i=chain.Count-1;i>=0;i--)
        {
            VolatilityShift? matched=null;
            foreach(var shift in chain[i].VolatilityShifts)
            {
                var applies=shift.ParallelSurface?input.SurfaceId is {} sid&&shift.InputId==sid:shift.InputId==input.Id;
                if(!applies)continue;
                if(matched is not null)
                    throw Error("scenario_volatility","A layer cannot shift the same volatility input twice; use an explicit nested layer.");
                matched=shift;
            }
            if(matched is null)continue;
            var size=new SignedRatio(matched.Size.ScaledValue,ExactDecimal.WorkingScale);
            if(matched.Convention==VolatilityShift.ParentAdditive)value+=size;
            else if(matched.Convention==VolatilityShift.ParentMultiplicative)value*=new SignedRatio(1,1)+size;
            else throw Error("scenario_volatility","Unsupported volatility shift convention.");
            if(value.Numerator.Sign<0)throw Error("scenario_volatility","A shifted volatility cannot be negative.");
            if(matched.ParallelSurface&&basePositive&&value.Numerator.Sign<=0)
                throw Error("scenario_volatility","A parallel surface volatility shift must keep positive volatilities strictly positive.");
        }
        return value;
    }
    public string? ClockPolicy=>Clock?.Policy??Parent?.ClockPolicy;
    public DateTimeOffset CalculationAt {get;}
    public GraphWork Work=>ReferenceEquals(session,Parent?.session)?default:session.Work;
    public ImmutableArray<ResolvedCurveShift> Shifts{get;}
    internal ImmutableArray<ImmutableArray<ResolvedCurveShift>> Layers{get;}
    internal TargetIndex Targets=>targets;

    private ConnectedScenario(ConnectedCurvePlan plan,GraphSession<ExactUnitPrice> session,TargetIndex targets,
        string id,ConnectedScenario? parent,ImmutableArray<ResolvedCurveShift> shifts,ImmutableArray<ImmutableArray<ResolvedCurveShift>> layers,ClockChange? clock=null,ImmutableArray<VolatilityShift> volatility=default,string? volatilityDynamics=null)
    {VolatilityShifts=volatility.IsDefault?[]:volatility;hasVolatilityShifts=!VolatilityShifts.IsEmpty||(parent?.hasVolatilityShifts??false);VolatilityDynamics=volatilityDynamics??parent?.VolatilityDynamics;Clock=clock;CalculationAt=clock?.At??parent?.CalculationAt??plan.Context.ValuationAt;Plan=plan;this.session=session;this.targets=targets;Id=id;Parent=parent;ParentId=parent?.Id;Shifts=shifts;Layers=layers;}

    public static ConnectedScenario Base(ConnectedCurvePlan plan,ConnectedCalculationCache? cache=null,CancellationToken cancellation=default,string? volatilityDynamics=null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        cancellation.ThrowIfCancellationRequested();
        var dynamics=Options.VolSurfaceDynamics.ValidateOptional(volatilityDynamics);
        // Omit volatilityDynamics from the base digest when null or sticky_strike_v1 so pre-0473 scenario IDs stay byte-identical.
        var id=Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            dynamics==Options.VolSurfaceDynamics.StickyMoneynessModel
                ?(object)new{version=IdentityVersion,plan=plan.ManifestId,context=plan.Context,policy=ConnectedCurves.NumericalPolicy,volatilityDynamics=dynamics}
                :new{version=IdentityVersion,plan=plan.ManifestId,context=plan.Context,policy=ConnectedCurves.NumericalPolicy})));
        try{return new(plan,cache?.Bind(plan,cancellation)??plan.CreateSession(),new(plan),id,null,[],[],volatilityDynamics:dynamics);}
        catch(CalculationException error){throw new MarketDataException(error.Code,error.Message);}
    }

    public ExactUnitPrice Price(CurvePointKey point,CancellationToken cancellation=default)
    {
        try{return session.Get(Plan.IndexOf(point),cancellation);}
        catch(CalculationException error){throw new MarketDataException(error.Code,error.Message);}
    }

    public ImmutableArray<ConnectedCurvePoint> ResolveTarget(CurveShockCoordinate coordinate,CurveShockTarget target,CancellationToken cancellation=default)
        =>ResolveTarget(targets,coordinate,target,cancellation);
    private static ImmutableArray<ConnectedCurvePoint> ResolveTarget(TargetIndex targets,CurveShockCoordinate coordinate,CurveShockTarget target,CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if(!Enum.IsDefined(coordinate))throw Error("scenario_coordinate","Select a supported price-input or computed-output coordinate.");
        if(target is null)throw Error("scenario_target","Supply an explicit curve target.");
        var selected=targets.Resolve(target,cancellation);
        foreach(var point in selected)
        {
            cancellation.ThrowIfCancellationRequested();var source=point.Expression as ConnectedSource;
            if(coordinate==CurveShockCoordinate.MarketQuote&&(source is null||source.Input.Use!=InputUse.Variable))
                throw Error("scenario_coordinate","An input shock requires a live primitive quote; frozen facts and computed outputs are different coordinates.");
            if(coordinate==CurveShockCoordinate.ComputedOutput&&source is not null)
                throw Error("scenario_coordinate","An output shock requires a computed curve point; select the input coordinate for primitive quotes.");
        }
        return selected;
    }

    public void ValidateShifts(ImmutableArray<CurveShift> shifts,CancellationToken cancellation=default)
        =>_=ResolveShifts(shifts,point=>Price(point,cancellation),cancellation);

    public ConnectedScenario WithShifts(ImmutableArray<CurveShift> shifts,CancellationToken cancellation=default)
        =>WithLayer(shifts,null,[],cancellation);
    public ConnectedScenario WithClock(ClockChange clock,CancellationToken cancellation=default)
        =>WithLayer([],clock,[],cancellation);
    public ConnectedScenario WithLayer(ImmutableArray<CurveShift> shifts,ClockChange? clock,ImmutableArray<VolatilityShift> volatility,CancellationToken cancellation=default)
    {
        cancellation.ThrowIfCancellationRequested();
        if(Depth>=GraphSession<ExactUnitPrice>.MaximumDepth)throw Error("scenario_depth","The scenario layer depth exceeds the supported bound.");
        if(shifts.IsDefault||volatility.IsDefault||shifts.IsEmpty&&clock is null&&volatility.IsEmpty)
            throw Error("scenario_shift","Supply an explicit nonempty typed scenario layer.");
        clock?.Require(Plan.Context.ValuationAt,CalculationAt);
        if(volatility.Any(v=>v is null||v.InputId==Guid.Empty||v.Size==default||
            v.Convention is not(VolatilityShift.ParentAdditive or VolatilityShift.ParentMultiplicative)||
            v.Convention==VolatilityShift.ParentMultiplicative&&v.Size.CompareTo(NegativeOne)<=0)||
            volatility.Select(v=>(v.ParallelSurface,v.InputId)).Distinct().Count()!=volatility.Length)
            throw Error("scenario_volatility","Supply distinct exact volatility inputs or surfaces and explicit nonzero parent-additive or parent-multiplicative (size > -1) annualized shifts.");
        var ordered=shifts.IsEmpty?[]:ResolveShifts(shifts,point=>Price(point,cancellation),cancellation);
        var vol=volatility.OrderBy(v=>v.ParallelSurface).ThenBy(v=>v.InputId).ToImmutableArray();
        var child=session;
        if(!ordered.IsEmpty)
        {
            try{child=session.WithOffsets(ordered.ToDictionary(s=>s.Node,s=>ExactUnitPrice.FromPrice(new(s.Size,s.Unit))),cancellation);}
            catch(CalculationException error){throw new MarketDataException(error.Code,error.Message);}
        }
        // A price graph is one projection of this ancestry. Clock and volatility
        // edits share it unchanged; pricers consume all edits from this one child.
        // Emit parallelSurface only when true so pre-0470 direct-shift scenario hashes stay byte-identical.
        var id=Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {version=IdentityVersion,parent=Id,clock,volatility=vol.Select<VolatilityShift,object>(v=>v.ParallelSurface
            ?new{v.InputId,size=v.Size.ToString(),v.Convention,v.ParallelSurface}
            :new{v.InputId,size=v.Size.ToString(),v.Convention}),
            prices=ordered.Select(s=>new{s.Coordinate,s.Point,size=s.Size.ToString(),currency=s.Unit.Currency,quantity=s.Unit.Quantity,multiplier=s.Unit.Multiplier.ToString(),s.Input,s.Observation})})));
        return new(Plan,child,targets,id,this,ordered,Layers.Add(ordered),clock,vol,VolatilityDynamics);
    }

    internal ImmutableArray<ResolvedCurveShift> ResolveShifts(ImmutableArray<CurveShift> shifts,Func<CurvePointKey,ExactUnitPrice> price,CancellationToken cancellation)
        =>ResolveShifts(Plan,targets,shifts,price,cancellation);
    internal static ImmutableArray<ResolvedCurveShift> ResolveShifts(ConnectedCurvePlan plan,TargetIndex targets,
        ImmutableArray<CurveShift> shifts,Func<CurvePointKey,ExactUnitPrice> price,CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if(shifts.IsDefaultOrEmpty||shifts.Any(s=>s is null||s.Target is null||s.Unit is null||s.Size==default||s.Convention!=CurveShift.ParentAdditive))
            throw Error("scenario_shift","Supply nonzero signed absolute shifts with explicit targets, units and the parent-additive convention.");
        var resolved=new Dictionary<int,ResolvedCurveShift>();
        foreach(var shift in shifts)
        {
            var selected=ResolveTarget(targets,shift.Coordinate,shift.Target,cancellation);var aliases=new HashSet<int>();
            foreach(var point in selected)
            {
                cancellation.ThrowIfCancellationRequested();var node=plan.IndexOf(point.Key);
                if(!aliases.Add(node))continue; // Exact aliases of one input receive one shared shift.
                if(resolved.ContainsKey(node))throw Error("scenario_target","A layer cannot shift the same resolved coordinate twice; use an explicit nested layer.");
                if(point.Unit!=shift.Unit)throw Error("unit_mismatch","A shift must retain its target's exact price unit and quote multiplier.");
                var source=point.Expression as ConnectedSource;
                if(shift.Coordinate==CurveShockCoordinate.MarketQuote)
                {
                    var moved=price(point.Key).Add(ExactUnitPrice.FromPrice(new(shift.Size,shift.Unit))).ToUnitPriceExact();
                    if(moved.Value.CompareTo(source!.Quote.Minimum)<0||moved.Value.CompareTo(source!.Quote.Maximum)>0)
                        throw Error("price_domain","The shifted quote is outside its explicitly selected domain.");
                }
                resolved.Add(node,new(shift.Coordinate,point.Key,node,shift.Unit,shift.Size,source?.Input,source?.Observation.Key));
            }
        }
        return resolved.Values.OrderBy(s=>s.Node).ToImmutableArray();
    }

    internal sealed class TargetIndex
    {
        private sealed class CurvePoints
        {
            public ConnectedCurvePoint[] Ordered{get;}
            public int[] MaximumEnd{get;}
            public Dictionary<ContractKey,ConnectedCurvePoint[]> Contracts{get;}
            public CurvePoints(IEnumerable<ConnectedCurvePoint> points)
            {
                Ordered=points.OrderBy(p=>p.DeliveryFrom).ThenBy(p=>p.DeliveryTo).ThenBy(p=>p.Key.PointId).ToArray();
                MaximumEnd=new int[Ordered.Length];var end=0;
                for(var i=0;i<Ordered.Length;i++){end=Math.Max(end,Ordered[i].DeliveryTo.DayNumber);MaximumEnd[i]=end;}
                Contracts=Ordered.Where(p=>p.Contract is not null).GroupBy(p=>p.Contract!.Key).ToDictionary(g=>g.Key,g=>g.ToArray());
            }
        }
        private readonly ConnectedCurvePlan plan;
        private readonly Dictionary<CurveKey,CurvePoints> curves;
        public TargetIndex(ConnectedCurvePlan plan)
        {this.plan=plan;curves=plan.Points.Values.GroupBy(p=>p.Key.Curve).ToDictionary(g=>g.Key,g=>new CurvePoints(g));}
        public ImmutableArray<ConnectedCurvePoint> Resolve(CurveShockTarget target,CancellationToken cancellation)
        {
            if(!curves.TryGetValue(target.Curve,out var curve))throw Error("scenario_target","The exact target curve is outside this resolved calculation plan.");
            IEnumerable<ConnectedCurvePoint> selected;
            switch(target)
            {
                case ParallelCurveTarget: selected=curve.Ordered;break;
                case ContractCurveTarget contract:
                    if(!curve.Contracts.TryGetValue(contract.Contract,out var matches))throw Error("scenario_target","The exact dated contract is absent from the selected curve.");
                    selected=matches;break;
                case PointCurveTarget points:
                    if(points.Points.IsDefaultOrEmpty||points.Points.Any(p=>p==Guid.Empty)||points.Points.Distinct().Count()!=points.Points.Length)
                        throw Error("scenario_target","Select distinct retained point identities for a curve bucket.");
                    selected=points.Points.Order().Select(id=>plan.Points.TryGetValue(new(target.Curve,id),out var point)?point:
                        throw Error("scenario_target","A selected point is absent from this exact curve version."));break;
                case DeliveryBucketCurveTarget bucket:
                    if(bucket.From>=bucket.To||bucket.Convention!=DeliveryBucketCurveTarget.WholeDelivery)
                        throw Error("scenario_bucket","Select a nonempty half-open delivery bucket and its whole-point containment convention.");
                    var start=0;var end=curve.Ordered.Length;
                    while(start<end){var middle=start+(end-start)/2;if(curve.MaximumEnd[middle]<=bucket.From.DayNumber)start=middle+1;else end=middle;}
                    var contained=new List<ConnectedCurvePoint>();
                    for(var i=start;i<curve.Ordered.Length&&curve.Ordered[i].DeliveryFrom<bucket.To;i++)
                    {
                        cancellation.ThrowIfCancellationRequested();var point=curve.Ordered[i];
                        if(point.PointDate is not null||point.DeliveryTo<=bucket.From)continue;
                        if(point.DeliveryFrom<bucket.From||point.DeliveryTo>bucket.To)
                            throw Error("scenario_bucket","A bucket boundary splits a retained curve point; select explicit points or a supported full delivery range.");
                        contained.Add(point);
                    }
                    selected=contained;break;
                default:throw Error("scenario_target","Unsupported curve target selection.");
            }
            var result=selected.ToImmutableArray();
            if(result.IsEmpty)throw Error("scenario_target","The selected curve bucket contains no retained points.");
            return result;
        }
    }
    private static MarketDataException Error(string code,string message)=>new(code,message);
}
