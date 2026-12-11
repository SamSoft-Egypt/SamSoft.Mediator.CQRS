using SamSoft.Mediator.CQRS.Abstractions;
using SamSoft.Mediator.CQRS.Tests.OrderingZeta;

namespace SamSoft.Mediator.CQRS.Tests.OrderingAlpha;

[HandlerOrder(1)]
public sealed class AlphaAssemblyOrderedHandler : INotificationHandler<CrossAssemblyNote>
{
    public Task Handle(CrossAssemblyNote notification, CancellationToken cancellationToken)
    {
        lock (notification.Log) notification.Log.Add("alpha:1");
        return Task.CompletedTask;
    }
}

public sealed class ZzzAlphaAssemblyUnorderedHandler : INotificationHandler<CrossAssemblyNote>
{
    public Task Handle(CrossAssemblyNote notification, CancellationToken cancellationToken)
    {
        lock (notification.Log) notification.Log.Add("alpha:none");
        return Task.CompletedTask;
    }
}

[HandlerOrder(2)]
public sealed class AlphaOrder2Handler : INotificationHandler<ModuleOrderNote>
{
    public Task Handle(ModuleOrderNote notification, CancellationToken cancellationToken)
    {
        notification.Log.Add("alpha:2");
        return Task.CompletedTask;
    }
}
