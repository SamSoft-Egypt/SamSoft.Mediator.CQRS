using Microsoft.Extensions.DependencyInjection;
using SamSoft.Mediator.CQRS.Abstractions;
using SamSoft.Mediator.CQRS.Tests.OrderingAlpha;
using SamSoft.Mediator.CQRS.Tests.OrderingZeta;

namespace SamSoft.Mediator.CQRS.Tests;

// Class names below are chosen so alphabetical order disagrees with the expected execution order.

file sealed class Probe
{
    private readonly List<string> _log = [];
    private readonly TaskCompletionSource _bothStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _started;

    public CancellationTokenSource Cts { get; } = new();

    public IReadOnlyList<string> Log
    {
        get { lock (_log) return _log.ToArray(); }
    }

    public void Add(string entry)
    {
        lock (_log) _log.Add(entry);
    }

    /// <summary>Completes once two handlers have started: only possible when they run concurrently.</summary>
    public Task ArriveAndWaitForPeer(CancellationToken ct)
    {
        if (Interlocked.Increment(ref _started) == 2)
        {
            _bothStarted.TrySetResult();
        }

        return _bothStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
    }
}

file sealed record OrderNote(Probe Probe) : INotification;

[HandlerOrder(2)]
file sealed class MikeRunsSecond : INotificationHandler<OrderNote>
{
    public async Task Handle(OrderNote n, CancellationToken ct)
    {
        n.Probe.Add("2:start");
        await Task.Delay(20, ct);
        n.Probe.Add("2:end");
    }
}

file sealed class AlphaRunsLast : INotificationHandler<OrderNote>
{
    public Task Handle(OrderNote n, CancellationToken ct)
    {
        n.Probe.Add("none");
        return Task.CompletedTask;
    }
}

[HandlerOrder(1)]
file sealed class ZuluRunsFirst : INotificationHandler<OrderNote>
{
    public async Task Handle(OrderNote n, CancellationToken ct)
    {
        n.Probe.Add("1:start");
        await Task.Delay(40, ct);
        n.Probe.Add("1:end");
    }
}

// --- Negative / zero / int.MaxValue ---

file sealed record SignNote(Probe Probe) : INotification;

[HandlerOrder(0)]
file sealed class AaaZeroOrder : INotificationHandler<SignNote>
{
    public Task Handle(SignNote n, CancellationToken ct)
    {
        n.Probe.Add("0");
        return Task.CompletedTask;
    }
}

[HandlerOrder(-5)]
file sealed class ZzzNegativeOrder : INotificationHandler<SignNote>
{
    public Task Handle(SignNote n, CancellationToken ct)
    {
        n.Probe.Add("-5");
        return Task.CompletedTask;
    }
}

[HandlerOrder(int.MaxValue)]
file sealed class MmmMaxValueOrder : INotificationHandler<SignNote>
{
    public Task Handle(SignNote n, CancellationToken ct)
    {
        n.Probe.Add("max");
        return Task.CompletedTask;
    }
}

file sealed class AaaNoOrderAtAll : INotificationHandler<SignNote>
{
    public Task Handle(SignNote n, CancellationToken ct)
    {
        n.Probe.Add("none");
        return Task.CompletedTask;
    }
}

// --- Same order, sequential tie-break by registration ---

file sealed record TieNote(Probe Probe) : INotification;

[HandlerOrder(1)]
file sealed class TieZulu : INotificationHandler<TieNote>
{
    public async Task Handle(TieNote n, CancellationToken ct)
    {
        n.Probe.Add("zulu:start");
        await Task.Delay(30, ct);
        n.Probe.Add("zulu:end");
    }
}

[HandlerOrder(1)]
file sealed class TieAlpha : INotificationHandler<TieNote>
{
    public async Task Handle(TieNote n, CancellationToken ct)
    {
        n.Probe.Add("alpha:start");
        await Task.Delay(1, ct);
        n.Probe.Add("alpha:end");
    }
}

[HandlerOrder(1)]
file sealed class TieMike : INotificationHandler<TieNote>
{
    public Task Handle(TieNote n, CancellationToken ct)
    {
        n.Probe.Add("mike:start");
        n.Probe.Add("mike:end");
        return Task.CompletedTask;
    }
}

// --- Parallel grouping ---

file sealed record GroupNote(Probe Probe) : INotification;

[HandlerOrder(1)]
file sealed class GroupZulu : INotificationHandler<GroupNote>
{
    public async Task Handle(GroupNote n, CancellationToken ct)
    {
        n.Probe.Add("zulu:start");
        await n.Probe.ArriveAndWaitForPeer(ct);
        await Task.Delay(30, ct);
        n.Probe.Add("zulu:end");
    }
}

[HandlerOrder(1)]
file sealed class GroupAlpha : INotificationHandler<GroupNote>
{
    public async Task Handle(GroupNote n, CancellationToken ct)
    {
        n.Probe.Add("alpha:start");
        await n.Probe.ArriveAndWaitForPeer(ct);
        await Task.Delay(5, ct);
        n.Probe.Add("alpha:end");
    }
}

[HandlerOrder(2)]
file sealed class GroupAaaNext : INotificationHandler<GroupNote>
{
    public Task Handle(GroupNote n, CancellationToken ct)
    {
        n.Probe.Add("next");
        return Task.CompletedTask;
    }
}

// --- Failure ---

file sealed record FailNote(Probe Probe) : INotification;

[HandlerOrder(1)]
file sealed class FailZuluFirst : INotificationHandler<FailNote>
{
    public Task Handle(FailNote n, CancellationToken ct) => throw new InvalidOperationException("first failed");
}

[HandlerOrder(2)]
file sealed class FailAaaNeverRuns : INotificationHandler<FailNote>
{
    public Task Handle(FailNote n, CancellationToken ct)
    {
        n.Probe.Add("should-not-run");
        return Task.CompletedTask;
    }
}

file sealed record GroupFaultNote(Probe Probe) : INotification;

[HandlerOrder(1)]
file sealed class FaultZulu : INotificationHandler<GroupFaultNote>
{
    public async Task Handle(GroupFaultNote n, CancellationToken ct)
    {
        await Task.Yield();
        throw new InvalidOperationException("zulu fault");
    }
}

[HandlerOrder(1)]
file sealed class FaultAlpha : INotificationHandler<GroupFaultNote>
{
    public async Task Handle(GroupFaultNote n, CancellationToken ct)
    {
        await Task.Yield();
        throw new ArgumentException("alpha fault");
    }
}

[HandlerOrder(1)]
file sealed class FaultSiblingWaitsForCancel : INotificationHandler<GroupFaultNote>
{
    public async Task Handle(GroupFaultNote n, CancellationToken ct)
    {
        try
        {
            await Task.Delay(Timeout.Infinite, ct);
        }
        catch (OperationCanceledException)
        {
            n.Probe.Add("sibling-canceled");
            throw;
        }
    }
}

[HandlerOrder(2)]
file sealed class FaultAaaNextGroup : INotificationHandler<GroupFaultNote>
{
    public Task Handle(GroupFaultNote n, CancellationToken ct)
    {
        n.Probe.Add("next-group");
        return Task.CompletedTask;
    }
}

// --- Cancellation between handlers / groups ---

file sealed record CancelNote(Probe Probe) : INotification;

[HandlerOrder(1)]
file sealed class CancelZuluCancelsCaller : INotificationHandler<CancelNote>
{
    public async Task Handle(CancelNote n, CancellationToken ct)
    {
        n.Probe.Add("1");
        await n.Probe.Cts.CancelAsync();
    }
}

[HandlerOrder(2)]
file sealed class CancelAaaNeverRuns : INotificationHandler<CancelNote>
{
    public Task Handle(CancelNote n, CancellationToken ct)
    {
        n.Probe.Add("should-not-run");
        return Task.CompletedTask;
    }
}

// --- Inheritance ---

file sealed record InheritNote(Probe Probe) : INotification;

[HandlerOrder(1)]
file class ZuluOrderedBase : INotificationHandler<InheritNote>
{
    protected virtual string Name => "base";

    public Task Handle(InheritNote n, CancellationToken ct)
    {
        n.Probe.Add(Name);
        return Task.CompletedTask;
    }
}

// No attribute here: [HandlerOrder] is not inherited, so this handler is unordered.
file sealed class AaaDerivedOfOrdered : ZuluOrderedBase
{
    protected override string Name => "derived";
}

[HandlerOrder(2)]
file sealed class MiddleSecond : INotificationHandler<InheritNote>
{
    public Task Handle(InheritNote n, CancellationToken ct)
    {
        n.Probe.Add("second");
        return Task.CompletedTask;
    }
}

// --- Handler cancels a token of its own (for example a private timeout) ---

file sealed record OwnTokenNote(Probe Probe, CancellationTokenSource Own) : INotification;

[HandlerOrder(1)]
file sealed class OwnTokenTimesOut : INotificationHandler<OwnTokenNote>
{
    public async Task Handle(OwnTokenNote n, CancellationToken ct)
    {
        await n.Own.CancelAsync();
        await Task.Delay(Timeout.Infinite, n.Own.Token); // throws OCE for a token that is not the group token
    }
}

[HandlerOrder(1)]
file sealed class OwnTokenSibling : INotificationHandler<OwnTokenNote>
{
    public async Task Handle(OwnTokenNote n, CancellationToken ct)
    {
        try
        {
            await Task.Delay(Timeout.Infinite, ct);
        }
        catch (OperationCanceledException)
        {
            n.Probe.Add("sibling-canceled");
            throw;
        }
    }
}

[HandlerOrder(1)]
file sealed class OwnTokenAlsoFaults : INotificationHandler<OwnTokenNote>
{
    public async Task Handle(OwnTokenNote n, CancellationToken ct)
    {
        await Task.Yield();
        throw new InvalidOperationException("also faulted");
    }
}

[HandlerOrder(2)]
file sealed class OwnTokenNextGroup : INotificationHandler<OwnTokenNote>
{
    public Task Handle(OwnTokenNote n, CancellationToken ct)
    {
        n.Probe.Add("next-group");
        return Task.CompletedTask;
    }
}

[Collection(nameof(NonParallelCollection))]
public class HandlerOrderTests
{
    private static ServiceProvider Build(
        NotificationPublishStrategy strategy,
        Action<IServiceCollection>? register = null,
        Action<MediatorOptions>? configure = null)
    {
        var services = new ServiceCollection();
        register?.Invoke(services);
        services.AddMediatorService(options =>
        {
            options.DefaultNotificationPublishStrategy = strategy;
            options.RegisterHandlersFromCallingAssembly = false;
            options.Lifetime = ServiceLifetime.Singleton;
            configure?.Invoke(options);
        });
        return services.BuildServiceProvider();
    }

    private static Task Publish<T>(ServiceProvider sp, T note, CancellationToken ct) where T : INotification =>
        sp.GetRequiredService<IMediator>().Publish(note, ct);

    [Theory]
    [InlineData(NotificationPublishStrategy.Sequential)]
    [InlineData(NotificationPublishStrategy.Parallel)]
    public async Task OrderedHandlers_RunByOrder_ThenUnordered_RegardlessOfRegistrationOrClassName(
        NotificationPublishStrategy strategy)
    {
        await using var sp = Build(strategy, s =>
        {
            s.AddTransient<INotificationHandler<OrderNote>, AlphaRunsLast>();
            s.AddTransient<INotificationHandler<OrderNote>, MikeRunsSecond>();
            s.AddTransient<INotificationHandler<OrderNote>, ZuluRunsFirst>();
        });

        var note = new OrderNote(new Probe());
        await Publish(sp, note, TestCancel.Token);

        Assert.Equal(["1:start", "1:end", "2:start", "2:end", "none"], note.Probe.Log);
    }

    [Theory]
    [InlineData(NotificationPublishStrategy.Sequential)]
    [InlineData(NotificationPublishStrategy.Parallel)]
    public async Task NegativeOrder_IsLegal_SortsBeforeZero_AndMaxValueStillPrecedesUnordered(
        NotificationPublishStrategy strategy)
    {
        await using var sp = Build(strategy, s =>
        {
            s.AddTransient<INotificationHandler<SignNote>, AaaNoOrderAtAll>();
            s.AddTransient<INotificationHandler<SignNote>, MmmMaxValueOrder>();
            s.AddTransient<INotificationHandler<SignNote>, AaaZeroOrder>();
            s.AddTransient<INotificationHandler<SignNote>, ZzzNegativeOrder>();
        });

        var note = new SignNote(new Probe());
        await Publish(sp, note, TestCancel.Token);

        Assert.Equal(["-5", "0", "max", "none"], note.Probe.Log);
    }

    [Fact]
    public async Task Sequential_SameOrder_RunsOneByOne_InRegistrationOrder()
    {
        await using var sp = Build(NotificationPublishStrategy.Sequential, s =>
        {
            s.AddTransient<INotificationHandler<TieNote>, TieZulu>();
            s.AddTransient<INotificationHandler<TieNote>, TieAlpha>();
            s.AddTransient<INotificationHandler<TieNote>, TieMike>();
        });

        var note = new TieNote(new Probe());
        await Publish(sp, note, TestCancel.Token);

        Assert.Equal(
            ["zulu:start", "zulu:end", "alpha:start", "alpha:end", "mike:start", "mike:end"],
            note.Probe.Log);
    }

    [Fact]
    public async Task Parallel_SameOrder_RunsConcurrently_AndNextOrderWaitsForTheGroup()
    {
        await using var sp = Build(NotificationPublishStrategy.Parallel, s =>
        {
            s.AddTransient<INotificationHandler<GroupNote>, GroupAaaNext>();
            s.AddTransient<INotificationHandler<GroupNote>, GroupZulu>();
            s.AddTransient<INotificationHandler<GroupNote>, GroupAlpha>();
        });

        var note = new GroupNote(new Probe());
        // Each group-1 handler blocks until its peer has started, so this would time out if they ran one by one.
        await Publish(sp, note, TestCancel.Token);

        var log = note.Probe.Log;
        Assert.Equal("next", log[^1]);
        Assert.Equal(5, log.Count);
        var firstEnd = log.ToList().FindIndex(e => e.EndsWith(":end", StringComparison.Ordinal));
        Assert.All(["zulu:start", "alpha:start"], start => Assert.True(log.ToList().IndexOf(start) < firstEnd));
    }

    [Theory]
    [InlineData(NotificationPublishStrategy.Sequential)]
    [InlineData(NotificationPublishStrategy.Parallel)]
    public async Task Failure_InAGroup_PreventsNextGroup(NotificationPublishStrategy strategy)
    {
        await using var sp = Build(strategy, s =>
        {
            s.AddTransient<INotificationHandler<FailNote>, FailAaaNeverRuns>();
            s.AddTransient<INotificationHandler<FailNote>, FailZuluFirst>();
        });

        var note = new FailNote(new Probe());
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await Publish(sp, note, TestCancel.Token));

        Assert.Empty(note.Probe.Log);
    }

    [Fact]
    public async Task Parallel_FaultingGroup_SurfacesEveryFault_CancelsSiblings_AndSkipsNextGroup()
    {
        await using var sp = Build(NotificationPublishStrategy.Parallel, s =>
        {
            s.AddTransient<INotificationHandler<GroupFaultNote>, FaultAaaNextGroup>();
            s.AddTransient<INotificationHandler<GroupFaultNote>, FaultSiblingWaitsForCancel>();
            s.AddTransient<INotificationHandler<GroupFaultNote>, FaultZulu>();
            s.AddTransient<INotificationHandler<GroupFaultNote>, FaultAlpha>();
        });

        var note = new GroupFaultNote(new Probe());
        var ex = await Assert.ThrowsAsync<AggregateException>(async () =>
            await Publish(sp, note, TestCancel.Token));

        Assert.Equal(2, ex.InnerExceptions.Count);
        Assert.Contains(ex.InnerExceptions, e => e is InvalidOperationException { Message: "zulu fault" });
        Assert.Contains(ex.InnerExceptions, e => e is ArgumentException { Message: "alpha fault" });
        Assert.Equal(["sibling-canceled"], note.Probe.Log);
    }

    [Theory]
    [InlineData(NotificationPublishStrategy.Sequential)]
    [InlineData(NotificationPublishStrategy.Parallel)]
    public async Task Cancellation_BeforeNextHandler_MeansItDoesNotRun(NotificationPublishStrategy strategy)
    {
        await using var sp = Build(strategy, s =>
        {
            s.AddTransient<INotificationHandler<CancelNote>, CancelAaaNeverRuns>();
            s.AddTransient<INotificationHandler<CancelNote>, CancelZuluCancelsCaller>();
        });

        var note = new CancelNote(new Probe());
        var ex = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await Publish(sp, note, note.Probe.Cts.Token));

        Assert.Equal(note.Probe.Cts.Token, ex.CancellationToken);
        Assert.Equal(["1"], note.Probe.Log);
    }

    [Theory]
    [InlineData(NotificationPublishStrategy.Sequential)]
    [InlineData(NotificationPublishStrategy.Parallel)]
    public async Task DerivedHandler_DoesNotInheritOrder_FromBaseClass(NotificationPublishStrategy strategy)
    {
        await using var sp = Build(strategy, s =>
        {
            // Registered first: if it inherited order 1 it would run before the others.
            s.AddTransient<INotificationHandler<InheritNote>, AaaDerivedOfOrdered>();
            s.AddTransient<INotificationHandler<InheritNote>, MiddleSecond>();
            s.AddTransient<INotificationHandler<InheritNote>, ZuluOrderedBase>();
        });

        var note = new InheritNote(new Probe());
        await Publish(sp, note, TestCancel.Token);

        Assert.Equal(["base", "second", "derived"], note.Probe.Log);
    }

    [Fact]
    public async Task Assemblies_RunInTheOrderGiven_NotByAssemblyOrTypeName()
    {
        var zeta = typeof(CrossAssemblyNote).Assembly;
        var alpha = typeof(AlphaAssemblyOrderedHandler).Assembly;

        await using (var sp = Build(NotificationPublishStrategy.Sequential,
                         configure: o => o.RegisterServicesFromAssemblies(zeta, alpha)))
        {
            var note = new CrossAssemblyNote([]);
            await Publish(sp, note, TestCancel.Token);
            Assert.Equal(["zeta:1", "alpha:1", "zeta:none", "alpha:none"], note.Log);
        }

        await using (var sp = Build(NotificationPublishStrategy.Sequential,
                         configure: o => o.RegisterServicesFromAssemblies(alpha, zeta)))
        {
            var note = new CrossAssemblyNote([]);
            await Publish(sp, note, TestCancel.Token);
            Assert.Equal(["alpha:1", "zeta:1", "alpha:none", "zeta:none"], note.Log);
        }
    }

    [Theory]
    [InlineData(NotificationPublishStrategy.Sequential, true)]
    [InlineData(NotificationPublishStrategy.Sequential, false)]
    [InlineData(NotificationPublishStrategy.Parallel, true)]
    [InlineData(NotificationPublishStrategy.Parallel, false)]
    public async Task DifferentOrders_AcrossAssemblies_RunByOrder_NotByAssemblyRegistrationOrder(
        NotificationPublishStrategy strategy, bool zetaFirst)
    {
        var zeta = typeof(ModuleOrderNote).Assembly;
        var alpha = typeof(AlphaOrder2Handler).Assembly;

        await using var sp = Build(strategy,
            configure: o => o.RegisterServicesFromAssemblies(zetaFirst ? [zeta, alpha] : [alpha, zeta]));

        var note = new ModuleOrderNote([]);
        await Publish(sp, note, TestCancel.Token);

        Assert.Equal(["zeta:1", "alpha:2", "zeta:3"], note.Log);
    }

    [Fact]
    public async Task WithinAnAssembly_UnorderedHandlers_FollowDeclarationOrder_NotTypeName()
    {
        await using var sp = Build(NotificationPublishStrategy.Sequential,
            configure: o => o.RegisterServicesFromAssemblies(typeof(WithinAssemblyNote).Assembly));

        var note = new WithinAssemblyNote([]);
        await Publish(sp, note, TestCancel.Token);

        Assert.Equal(["zulu", "alpha"], note.Log);
    }

    [Fact]
    public async Task Parallel_SingleFault_IsRethrownUnwrapped_MultipleFaultsAreAggregated()
    {
        // Same shape as Sequential and `await Task.WhenAll`: one fault is the fault itself.
        await using var sp = Build(NotificationPublishStrategy.Parallel, s =>
        {
            s.AddTransient<INotificationHandler<FailNote>, FailZuluFirst>();
        });

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await Publish(sp, new FailNote(new Probe()), TestCancel.Token));
        Assert.Equal("first failed", ex.Message);
    }

    [Fact]
    public async Task Parallel_HandlerOwnCancellation_IsAFault_CancelsSiblings_AndKeepsItsToken()
    {
        await using var sp = Build(NotificationPublishStrategy.Parallel, s =>
        {
            s.AddTransient<INotificationHandler<OwnTokenNote>, OwnTokenNextGroup>();
            s.AddTransient<INotificationHandler<OwnTokenNote>, OwnTokenSibling>();
            s.AddTransient<INotificationHandler<OwnTokenNote>, OwnTokenTimesOut>();
        });

        using var own = new CancellationTokenSource();
        var note = new OwnTokenNote(new Probe(), own);
        var ex = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await Publish(sp, note, TestCancel.Token));

        // The handler's own exception propagates (not a new OCE on the caller's token); the caller never cancelled.
        Assert.Equal(own.Token, ex.CancellationToken);
        Assert.NotEqual(TestCancel.Token, ex.CancellationToken);
        Assert.Equal(["sibling-canceled"], note.Probe.Log);
    }

    [Fact]
    public async Task Parallel_HandlerOwnCancellation_IsReportedWithOtherFaults()
    {
        await using var sp = Build(NotificationPublishStrategy.Parallel, s =>
        {
            s.AddTransient<INotificationHandler<OwnTokenNote>, OwnTokenTimesOut>();
            s.AddTransient<INotificationHandler<OwnTokenNote>, OwnTokenAlsoFaults>();
            s.AddTransient<INotificationHandler<OwnTokenNote>, OwnTokenNextGroup>();
        });

        using var own = new CancellationTokenSource();
        var note = new OwnTokenNote(new Probe(), own);
        var ex = await Assert.ThrowsAsync<AggregateException>(async () =>
            await Publish(sp, note, TestCancel.Token));

        Assert.Equal(2, ex.InnerExceptions.Count);
        Assert.Contains(ex.InnerExceptions, e => e is OperationCanceledException oce && oce.CancellationToken == own.Token);
        Assert.Contains(ex.InnerExceptions, e => e is InvalidOperationException { Message: "also faulted" });
        Assert.Empty(note.Probe.Log);
    }
}
