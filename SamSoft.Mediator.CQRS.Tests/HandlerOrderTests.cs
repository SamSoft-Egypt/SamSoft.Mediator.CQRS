using Microsoft.Extensions.DependencyInjection;
using SamSoft.Mediator.CQRS.Abstractions;

namespace SamSoft.Mediator.CQRS.Tests;

file sealed record OrderedNote(List<string> Log) : INotification;

// Registered out of order on purpose.
[HandlerOrder(2)]
file sealed class SecondHandler : INotificationHandler<OrderedNote>
{
    public async Task Handle(OrderedNote notification, CancellationToken cancellationToken)
    {
        notification.Log.Add("2:start");
        await Task.Delay(30, cancellationToken);
        notification.Log.Add("2:end");
    }
}

file sealed class UnorderedHandler : INotificationHandler<OrderedNote>
{
    public Task Handle(OrderedNote notification, CancellationToken cancellationToken)
    {
        lock (notification.Log) notification.Log.Add("last");
        return Task.CompletedTask;
    }
}

[HandlerOrder(1)]
file sealed class FirstHandler : INotificationHandler<OrderedNote>
{
    public async Task Handle(OrderedNote notification, CancellationToken cancellationToken)
    {
        notification.Log.Add("1:start");
        await Task.Delay(50, cancellationToken);
        notification.Log.Add("1:end");
    }
}

file sealed record FailingOrderedNote(List<string> Log) : INotification;

[HandlerOrder(1)]
file sealed class FailingFirstHandler : INotificationHandler<FailingOrderedNote>
{
    public Task Handle(FailingOrderedNote notification, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("first failed");
}

[HandlerOrder(2)]
file sealed class NeverRunHandler : INotificationHandler<FailingOrderedNote>
{
    public Task Handle(FailingOrderedNote notification, CancellationToken cancellationToken)
    {
        notification.Log.Add("should-not-run");
        return Task.CompletedTask;
    }
}

[Collection(nameof(NonParallelCollection))]
public class HandlerOrderTests
{
    private static ServiceProvider Build(NotificationPublishStrategy strategy, Action<IServiceCollection> register)
    {
        var services = new ServiceCollection();
        register(services);
        services.AddMediatorService(options =>
        {
            options.DefaultNotificationPublishStrategy = strategy;
            options.RegisterHandlersFromCallingAssembly = false;
            options.Lifetime = ServiceLifetime.Singleton;
        });
        return services.BuildServiceProvider();
    }

    [Theory]
    [InlineData(NotificationPublishStrategy.Sequential)]
    [InlineData(NotificationPublishStrategy.Parallel)]
    public async Task Handlers_RunInOrder_EachDependencyCompletesBeforeNext(NotificationPublishStrategy strategy)
    {
        await using var sp = Build(strategy, s =>
        {
            s.AddTransient<INotificationHandler<OrderedNote>, UnorderedHandler>();
            s.AddTransient<INotificationHandler<OrderedNote>, SecondHandler>();
            s.AddTransient<INotificationHandler<OrderedNote>, FirstHandler>();
        });

        var note = new OrderedNote([]);
        await sp.GetRequiredService<IMediator>().Publish(note, TestCancel.Token);

        Assert.Equal(["1:start", "1:end", "2:start", "2:end", "last"], note.Log);
    }

    [Theory]
    [InlineData(NotificationPublishStrategy.Sequential)]
    [InlineData(NotificationPublishStrategy.Parallel)]
    public async Task FailureInEarlierHandler_PreventsLaterHandlers(NotificationPublishStrategy strategy)
    {
        await using var sp = Build(strategy, s =>
        {
            s.AddTransient<INotificationHandler<FailingOrderedNote>, NeverRunHandler>();
            s.AddTransient<INotificationHandler<FailingOrderedNote>, FailingFirstHandler>();
        });

        var note = new FailingOrderedNote([]);
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await sp.GetRequiredService<IMediator>().Publish(note, TestCancel.Token));

        Assert.Empty(note.Log);
    }
}
