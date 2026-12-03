using OpenEtrm.Shared.Calculation;
using Xunit;

namespace OpenEtrm.Shared.Tests;

// These synchronous in-memory calls take an optional token that is itself under test here.
#pragma warning disable xUnit1051

public sealed class DependencyPlanTests
{
    [Fact(DisplayName = "cycles, duplicate edges and invalid node identities reject before execution")]
    public void InvalidPlansRejectBeforeExecution()
    {
        Reject("graph_plan",()=>DependencyPlan.Compile(-1,[]));
        Reject("graph_edge",()=>DependencyPlan.Compile(2,[new(0,2)]));
        Reject("graph_edge",()=>DependencyPlan.Compile(2,[new(1,0),new(1,0)]));
        Reject("graph_cycle",()=>DependencyPlan.Compile(2,[new(1,0),new(0,1)]));
        Reject("graph_cycle",()=>DependencyPlan.Compile(1,[new(0,0)]));
        Assert.Equal(0, DependencyPlan.Compile(0,[]).NodeCount);
    }

    [Fact(DisplayName = "a shared diamond evaluates once and nested output offsets survive upstream changes")]
    public void SharedDiamondEvaluatesOnceAndNestedOffsetsSurvive()
    {
        var plan=DependencyPlan.Compile(5,[new(2,0),new(2,1),new(3,2),new(4,2),new(4,3)]);
        var root=new GraphSession<long>(plan,(node,read,_)=>node switch
        {0=>2,1=>3,2=>read.Get(0)+read.Get(1),3=>read.Get(2)*read.Get(2),4=>read.Get(2)+read.Get(3),_=>throw new Exception()},checkedAdd);
        Assert.Equal(30L, root.Get(4));Assert.Equal(5L, root.Work.EvaluatedNodes);
        var outer=root.WithOffsets(new Dictionary<int,long>{{2,10}});
        Assert.Equal(240L, outer.Get(4));Assert.Equal(3, outer.Work.AffectedNodes);Assert.Equal(3L, outer.Work.EvaluatedNodes);
        var inner=outer.WithOffsets(new Dictionary<int,long>{{0,1}});
        Assert.Equal(272L, inner.Get(4)); // (2+1+3+10) + (2+1+3+10)^2
        var sibling=outer.WithOffsets(new Dictionary<int,long>{{0,-1}});
        Assert.Equal(210L, sibling.Get(4));Assert.Equal(240L, outer.Get(4));Assert.Equal(30L, root.Get(4));
        Assert.Equal(272L, inner.Get(4));Assert.Equal(4L, inner.Work.EvaluatedNodes);
        Assert.Equal(4L, inner.Work.TraversedAffectedEdges);
    }

    [Fact(DisplayName = "declared dependencies cover either nonlinear branch and undeclared reads fail")]
    public void DeclaredDependenciesCoverBranchesAndUndeclaredReadsFail()
    {
        var plan=DependencyPlan.Compile(4,[new(3,0),new(3,1),new(3,2)]);
        var root=new GraphSession<long>(plan,(node,read,_)=>node switch
        {0=>-1,1=>4,2=>7,3=>read.Get(0)<0?read.Get(1)*read.Get(1):read.Get(2)*read.Get(2),_=>throw new Exception()},checkedAdd);
        Assert.Equal(16L, root.Get(3));Assert.Equal(49L, root.WithOffsets(new Dictionary<int,long>{{0,2}}).Get(3));
        var hidden=new GraphSession<long>(plan,(node,read,_)=>node==0?read.Get(1):0,checkedAdd);
        Reject("graph_dependency",()=>hidden.Get(0));
        Reject("graph_node",()=>root.Get(4));
        Reject("graph_offset",()=>root.WithOffsets(new Dictionary<int,long>()));
        Reject("graph_node",()=>root.WithOffsets(new Dictionary<int,long>{{4,1}}));
    }

    [Fact(DisplayName = "deep execution and cycle checks use no recursive call stack")]
    public void DeepExecutionUsesNoRecursiveCallStack()
    {
        const int nodes=100_000;
        var plan=DependencyPlan.Compile(nodes,Enumerable.Range(1,nodes-1).Select(n=>new DependencyEdge(n,n-1)));
        var root=new GraphSession<long>(plan,(node,read,_)=>node==0?1:read.Get(node-1)+1,checkedAdd);
        Assert.Equal((long)nodes, root.Get(nodes-1));Assert.Equal((long)nodes, root.Work.EvaluatedNodes);
        var leaf=root.WithOffsets(new Dictionary<int,long>{{nodes-1,2}});
        Assert.Equal(nodes+2L, leaf.Get(nodes-1));Assert.Equal(1L, leaf.Work.EvaluatedNodes);Assert.Equal(1, leaf.Work.AffectedNodes);
    }

    [Fact(DisplayName = "sparse child allocation does not scale with total plan size")]
    public void SparseChildAllocationIsIndependentOfPlanSize()
    {
        var plan=DependencyPlan.Compile(1_000_000,[new(999_999,0)]);
        var root=new GraphSession<long>(plan,(node,read,_)=>node==999_999?read.Get(0)+1:1,checkedAdd);
        Assert.Equal(2L, root.Get(999_999));
        var before=GC.GetAllocatedBytesForCurrentThread();
        var child=root.WithOffsets(new Dictionary<int,long>{{0,1}});
        var allocated=GC.GetAllocatedBytesForCurrentThread()-before;
        Assert.False(allocated>100_000, $"A two-node change allocated {allocated} bytes.");
        Assert.Equal(2, child.Work.AffectedNodes);Assert.Equal(1L, child.Work.TraversedAffectedEdges);Assert.Equal(3L, child.Get(999_999));
    }

    [Fact(DisplayName = "parallel cold siblings safely share their lazy parent")]
    public void ParallelColdSiblingsShareTheirLazyParent()
    {
        var calls=0;var plan=DependencyPlan.Compile(3,[new(2,0),new(2,1)]);
        var root=new GraphSession<long>(plan,(node,read,_)=>{Interlocked.Increment(ref calls);return node==2?read.Get(0)*read.Get(1):node+2;},checkedAdd);
        var children=Enumerable.Range(1,24).Select(n=>root.WithOffsets(new Dictionary<int,long>{{0,n}})).ToArray();
        Parallel.For(0,children.Length,n=>Assert.Equal((n+3L)*3, children[n].Get(2)));
        Assert.Equal(6L, root.Get(2));Assert.Equal(3L, root.Work.EvaluatedNodes);Assert.Equal(51, calls);
        Assert.Equal(48L, children.Sum(c=>c.Work.EvaluatedNodes));
    }

    [Fact(DisplayName = "cancelled and failed evaluations cannot publish a cached value")]
    public void CancelledAndFailedEvaluationsPublishNothing()
    {
        using var cancellation=new CancellationTokenSource();var calls=0;
        var root=new GraphSession<long>(DependencyPlan.Compile(1,[]),(_,_,_)=>{calls++;if(calls==1)cancellation.Cancel();return 17;},checkedAdd);
        Cancel(()=>root.Get(0,cancellation.Token));Assert.Equal(0L, root.Work.EvaluatedNodes);
        Assert.Equal(17L, root.Get(0));Assert.Equal(2, calls);Assert.Equal(1L, root.Work.EvaluatedNodes);
        Cancel(()=>root.Get(0,cancellation.Token));
        Cancel(()=>root.WithOffsets(new Dictionary<int,long>{{0,1}},cancellation.Token));
        Cancel(()=>DependencyPlan.Compile(1,[],cancellation.Token));
        using var finishCancellation=new CancellationTokenSource();
        IEnumerable<DependencyEdge> CancelAtEnd()
        {finishCancellation.Cancel();yield break;}
        Cancel(()=>DependencyPlan.Compile(0,CancelAtEnd(),finishCancellation.Token));
        var failedCalls=0;
        var failed=new GraphSession<long>(DependencyPlan.Compile(1,[]),(_,_,_)=>++failedCalls==1?throw new InvalidOperationException("synthetic failure"):8,checkedAdd);
        Assert.Throws<InvalidOperationException>(()=>failed.Get(0));
        Assert.Equal(8L, failed.Get(0));Assert.Equal(1L, failed.Work.EvaluatedNodes);
    }

    [Fact(DisplayName = "offset mappings are copied and ancestry is explicitly bounded")]
    public void OffsetMappingsAreCopiedAndAncestryIsBounded()
    {
        var root=new GraphSession<long>(DependencyPlan.Compile(1,[]),(_,_,_)=>1,checkedAdd);
        var map=new Dictionary<int,long>{{0,2}};var child=root.WithOffsets(map);map[0]=100;
        Assert.Equal(3L, child.Get(0));
        for(var n=1;n<64;n++)child=child.WithOffsets(new Dictionary<int,long>{{0,1}});
        Assert.Equal(64, child.Depth);Assert.Equal(66L, child.Get(0));
        Reject("graph_depth",()=>child.WithOffsets(new Dictionary<int,long>{{0,1}}));Assert.Equal(1L, root.Get(0));
    }

    [Fact(DisplayName = "new admitted frames invalidate a diamond once without changing pinned scenarios")]
    public void NewFramesInvalidateDiamondOnceWithoutChangingPinnedScenarios()
    {
        var plan=DependencyPlan.Compile(5,[new(2,0),new(2,1),new(3,2),new(4,2),new(4,3)]);
        GraphEvaluator<long> Bind(long price,long multiplier)=>(node,read,_)=>node switch
        {0=>price,1=>multiplier,2=>read.Get(0)*read.Get(1),3=>read.Get(2)*read.Get(2),4=>read.Get(2)+read.Get(3),_=>throw new Exception()};
        var first=new GraphSession<long>(plan,Bind(2,3),checkedAdd);
        Assert.Equal(42L, first.Get(4));
        var pinned=first.WithOffsets(new Dictionary<int,long>{{0,1}});
        var next=first.Advance(Bind(4,3),[0]);
        Assert.Equal(156L, next.Get(4));Assert.Equal(4L, next.Work.EvaluatedNodes);
        Assert.Equal(42L, first.Get(4));Assert.Equal(90L, pinned.Get(4));
        var multiplier=next.Advance(Bind(4,2),[1]);
        Assert.Equal(72L, multiplier.Get(4));Assert.Equal(4L, multiplier.Work.EvaluatedNodes);
        // Advancement has no scenario ancestry and never accumulates old frames.
        for(var i=0;i<200;i++)multiplier=multiplier.Advance(Bind(4,2),[]);
        Assert.Equal(0, multiplier.Depth);Assert.Equal(72L, multiplier.Get(4));Assert.Equal(0L, multiplier.Work.EvaluatedNodes);
        Reject("graph_frame",()=>pinned.Advance(Bind(4,3),[0]));
    }

    [Fact(DisplayName = "advancement retains only completed values and isolates subsequent cold writes")]
    public void AdvancementRetainsCompletedValuesAndIsolatesColdWrites()
    {
        var plan=DependencyPlan.Compile(4,[new(2,0),new(3,1)]);
        var first=new GraphSession<long>(plan,(n,r,_)=>n<2?n+1:r.Get(n-2)*10,checkedAdd);
        Assert.Equal(10L, first.Get(2));
        var next=first.Advance((n,r,_)=>n<2?(n==0?3:2):r.Get(n-2)*10,[0]);
        Parallel.Invoke(()=>Assert.Equal(20L, first.Get(3)),()=>Assert.Equal(20L, next.Get(3)));
        Assert.Equal(10L, first.Get(2));Assert.Equal(30L, next.Get(2));
        Assert.Equal(4L, next.Work.EvaluatedNodes);
        using var cancelled=new CancellationTokenSource();cancelled.Cancel();
        Cancel(()=>first.Advance((_,_,_)=>0,[0],cancelled.Token));
    }

    [Fact(DisplayName = "frame memoization follows qualified slots when an independently compiled layout changes")]
    public void FrameMemoizationFollowsQualifiedSlotsAcrossLayouts()
    {
        var first=new GraphSession<long>(DependencyPlan.Compile(3,[new(2,0),new(2,1)]),(n,r,_)=>n<2?n+2:r.Get(0)*r.Get(1),checkedAdd);
        Assert.Equal(6L, first.Get(2));
        var reordered=DependencyPlan.Compile(3,[new(0,1),new(0,2)]);
        var next=first.Rebind(reordered,(n,r,_)=>n==0?r.Get(1)*r.Get(2):n==1?3:4,[2,1,0],[2]);
        Assert.Equal(12L, next.Get(0));Assert.Equal(2L, next.Work.EvaluatedNodes);Assert.Equal(6L, first.Get(2));
    }

    [Fact(DisplayName = "frame advancement cancels while a prior evaluation owns the session")]
    public async Task FrameAdvancementCancelsWhileEvaluationOwnsSession()
    {
        using var entered=new ManualResetEventSlim();using var waiting=new ManualResetEventSlim();using var release=new ManualResetEventSlim();using var cancellation=new CancellationTokenSource();
        var first=new GraphSession<long>(DependencyPlan.Compile(1,[]),(_,_,_)=>{entered.Set();release.Wait();return 2;},checkedAdd);
        var pricing=Task.Run(()=>first.Get(0));
        Assert.True(entered.Wait(TimeSpan.FromSeconds(2)), "The synthetic evaluation did not enter.");
        try
        {
            var advancing=Task.Run(()=>first.Advance((_,_,_)=>3,new AnnouncedChanges(waiting.Set),cancellation.Token));
            Assert.True(waiting.Wait(TimeSpan.FromSeconds(2)), "Frame advancement did not reach the occupied session.");
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>advancing.WaitAsync(TimeSpan.FromSeconds(2)));
        }
        finally{release.Set();await pricing;}
        Assert.Equal(2L, first.Get(0));
    }

    [Fact(DisplayName = "weighted vector work belongs to the evaluated session and excludes reused outputs")]
    public void WeightedWorkBelongsToEvaluatedSession()
    {
        var plan=DependencyPlan.Compile(3,[new(1,0)]);long[] weights=[0,720,30];
        var root=new GraphSession<long>(plan,(n,r,_)=>n==1?r.Get(0)+1:2,checkedAdd,workWeights:weights);
        weights[1]=999;
        Assert.Equal(3L, root.Get(1));Assert.Equal(720L, root.Work.EvaluatedWork);
        Assert.Equal(2L, root.Get(2));Assert.Equal(750L, root.Work.EvaluatedWork);
        var child=root.WithOffsets(new Dictionary<int,long>{{0,1}});
        Assert.Equal(4L, child.Get(1));Assert.Equal(2L, child.Get(2));Assert.Equal(720L, child.Work.EvaluatedWork);
        Assert.Equal(750L, root.Work.EvaluatedWork);
        var next=root.Advance((n,r,_)=>n==1?r.Get(0)+1:5,[0]);
        Assert.Equal(6L, next.Get(1));Assert.Equal(720L, next.Work.EvaluatedWork);
        var reordered=root.Rebind(DependencyPlan.Compile(3,[new(0,1)]),(n,r,_)=>n==0?r.Get(1)+1:8,[1,0,2],[1]);
        Assert.Equal(9L, reordered.Get(0));Assert.Equal(720L, reordered.Work.EvaluatedWork);
        Reject("graph_work",()=>new GraphSession<long>(plan,(_,_,_)=>0,checkedAdd,workWeights:[1,-1,0]));
        Reject("graph_work",()=>new GraphSession<long>(plan,(_,_,_)=>0,checkedAdd,workWeights:[1]));
        Reject("graph_work",()=>new GraphSession<long>(plan,(_,_,_)=>0,checkedAdd,workWeights:[long.MaxValue,1,0]));
    }

    [Fact(DisplayName = "adjacency is ascending for any declaration order and a repeated edge rejects wherever it appears")]
    public void AdjacencyIsAscendingAndRepeatedEdgesReject()
    {
        var plan=DependencyPlan.Compile(6,[new(5,3),new(4,0),new(5,1),new(4,2),new(5,0),new(3,0),new(5,2)]);
        Assert.Equal("0,1,2,3", string.Join(",",plan.Dependencies(5).ToArray()));Assert.Equal("0,2", string.Join(",",plan.Dependencies(4).ToArray()));
        Assert.Equal("3,4,5", string.Join(",",plan.Dependents(0).ToArray()));Assert.Equal("4,5", string.Join(",",plan.Dependents(2).ToArray()));
        Assert.Equal(0, plan.Dependencies(0).Length);Assert.Equal(0, plan.Dependents(5).Length);Assert.Equal(7, plan.EdgeCount);
        Reject("graph_edge",()=>DependencyPlan.Compile(4,[new(3,0),new(3,1),new(2,0),new(3,0)]));
    }

    [Fact(DisplayName = "nested scenarios stay exact on both sides of every storage block boundary")]
    public void NestedScenariosStayExactAcrossStorageBlockBoundaries()
    {
        int[] watched=[255,256,257,65_535,65_536,65_537];
        var plan=DependencyPlan.Compile(70_000,watched.Select(n=>new DependencyEdge(n,0)));
        var root=new GraphSession<long>(plan,(node,read,_)=>node==0?10:watched.Contains(node)?read.Get(0)+node:node,checkedAdd);
        long Shift(int node)=>node==256?1000:node==65_536?2000:0;
        foreach(var node in watched)Assert.Equal(10L+node, root.Get(node));
        var outer=root.WithOffsets(new Dictionary<int,long>{{256,1000},{65_536,2000}});
        var inner=outer.WithOffsets(new Dictionary<int,long>{{0,1}});
        foreach(var node in watched)Assert.Equal(11L+node+Shift(node), inner.Get(node));
        foreach(var node in watched)Assert.Equal(10L+node+Shift(node), outer.Get(node));
        foreach(var node in watched)Assert.Equal(10L+node, root.Get(node));
        Assert.Equal(2, outer.Work.AffectedNodes);Assert.Equal(2L, outer.Work.EvaluatedNodes);
        Assert.Equal(7, inner.Work.AffectedNodes);Assert.Equal(7L, inner.Work.EvaluatedNodes);
        Assert.Equal(300L, inner.Get(300));Assert.Equal(7L, inner.Work.EvaluatedNodes);
    }

    [Fact(DisplayName = "a failed deep evaluation leaves nothing behind for the next read")]
    public void FailedDeepEvaluationLeavesNothingBehind()
    {
        const int nodes=10_000;var fail=true;
        var plan=DependencyPlan.Compile(nodes,Enumerable.Range(1,nodes-1).Select(n=>new DependencyEdge(n,n-1)));
        var root=new GraphSession<long>(plan,(node,read,_)=>node==0?(fail?throw new InvalidOperationException("synthetic failure"):1):read.Get(node-1)+1,checkedAdd);
        Assert.Throws<InvalidOperationException>(()=>root.Get(nodes-1));
        Assert.Equal(0L, root.Work.EvaluatedNodes);
        fail=false;Assert.Equal(6L, root.Get(5));Assert.Equal(6L, root.Work.EvaluatedNodes);
        Assert.Equal((long)nodes, root.Get(nodes-1));Assert.Equal((long)nodes, root.Work.EvaluatedNodes);
    }

    [Fact(DisplayName = "repeated output reads do not allocate a stack per read")]
    public void RepeatedOutputReadsDoNotAllocatePerRead()
    {
        const int outputs=20_000;
        var plan=DependencyPlan.Compile(outputs+1,Enumerable.Range(1,outputs).Select(n=>new DependencyEdge(n,0)));
        var root=new GraphSession<long>(plan,(node,read,_)=>node==0?7:read.Get(0)+node,checkedAdd);
        Assert.Equal(8L, root.Get(1));
        var before=GC.GetAllocatedBytesForCurrentThread();
        long sum=0;for(var node=2;node<=outputs;node++)sum+=root.Get(node);
        var allocated=GC.GetAllocatedBytesForCurrentThread()-before;
        Assert.Equal(7L*(outputs-1)+(long)outputs*(outputs+1)/2-1, sum);
        Assert.False(allocated>1_000_000, $"{outputs-1} output reads allocated {allocated} bytes.");
    }

    [Fact(DisplayName = "a broad scenario allocates by touched storage block, not per affected node")]
    public void BroadScenarioAllocatesByTouchedStorageBlock()
    {
        const int outputs=100_000;
        var plan=DependencyPlan.Compile(outputs+1,Enumerable.Range(1,outputs).Select(n=>new DependencyEdge(n,0)));
        var root=new GraphSession<long>(plan,(node,read,_)=>node==0?7:read.Get(0)+node,checkedAdd);
        var before=GC.GetAllocatedBytesForCurrentThread();
        var child=root.WithOffsets(new Dictionary<int,long>{{0,1}});
        long sum=0;for(var node=1;node<=outputs;node++)sum+=child.Get(node);
        var allocated=GC.GetAllocatedBytesForCurrentThread()-before;
        Assert.Equal(8L*outputs+(long)outputs*(outputs+1)/2, sum);
        Assert.Equal(outputs+1, child.Work.AffectedNodes);Assert.Equal(outputs+1L, child.Work.EvaluatedNodes);Assert.Equal((long)outputs, child.Work.TraversedAffectedEdges);
        Assert.Equal(0L, root.Work.EvaluatedNodes);
        Assert.False(allocated>8_000_000, $"A {outputs}-output scenario allocated {allocated} bytes.");
    }

    [Fact(DisplayName = "a nested read of a scenario during its own inherited read keeps both evaluations intact")]
    public void NestedReadDuringInheritedReadKeepsBothEvaluations()
    {
        var plan=DependencyPlan.Compile(3,[new(2,1)]);GraphSession<long>? child=null;
        var root=new GraphSession<long>(plan,(node,read,_)=>
        {
            if(node==1&&child is not null)child.Get(0);
            return node==2?read.Get(1)+200:node*100;
        },checkedAdd);
        child=root.WithOffsets(new Dictionary<int,long>{{0,5},{2,7}});
        Assert.Equal(307L, child.Get(2));Assert.Equal(2L, child.Work.EvaluatedNodes);
        Assert.Equal(5L, child.Get(0));Assert.Equal(300L, root.Get(2));Assert.Equal(0L, root.Get(0));
    }

    private static void Reject(string code, Action action) =>
        Assert.Equal(code, Assert.Throws<CalculationException>(action).Code);

    private static void Cancel(Action action) => Assert.ThrowsAny<OperationCanceledException>(action);

    private static long checkedAdd(long left,long right)=>checked(left+right);
    private sealed class AnnouncedChanges(Action ready):IReadOnlyCollection<int>
    {
        public int Count=>1;
        public IEnumerator<int> GetEnumerator(){yield return 0;ready();}
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()=>GetEnumerator();
    }
}
