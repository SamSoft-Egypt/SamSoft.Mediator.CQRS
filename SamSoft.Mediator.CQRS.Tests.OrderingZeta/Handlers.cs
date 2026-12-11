using SamSoft.Mediator.CQRS.Abstractions;

namespace SamSoft.Mediator.CQRS.Tests.OrderingZeta;

/// <summary>Shared by the two ordering assemblies; handlers append their label to <see cref="Log"/>.</summary>
public sealed record CrossAssemblyNote(List<string> Log) : INotification;

// Class names are chosen so alphabetical order disagrees with the expected order.
[HandlerOrder(1)]
public sealed class ZetaAssemblyOrderedHandler : INotificationHandler<CrossAssemblyNote>
{
    public Task Handle(CrossAssemblyNote notification, CancellationToken cancellationToken)
    {
        lock (notification.Log) notification.Log.Add("zeta:1");
        return Task.CompletedTask;
    }
}

public sealed class AaaZetaAssemblyUnorderedHandler : INotificationHandler<CrossAssemblyNote>
{
    public Task Handle(CrossAssemblyNote notification, CancellationToken cancellationToken)
    {
        lock (notification.Log) notification.Log.Add("zeta:none");
        return Task.CompletedTask;
    }
}

public sealed record WithinAssemblyNote(List<string> Log) : INotification;

// Declared Zulu-then-Alpha: unordered handlers follow declaration order, not name order.
public sealed class WithinAssemblyZuluDeclaredFirst : INotificationHandler<WithinAssemblyNote>
{
    public Task Handle(WithinAssemblyNote notification, CancellationToken cancellationToken)
    {
        notification.Log.Add("zulu");
        return Task.CompletedTask;
    }
}

public sealed class WithinAssemblyAlphaDeclaredSecond : INotificationHandler<WithinAssemblyNote>
{
    public Task Handle(WithinAssemblyNote notification, CancellationToken cancellationToken)
    {
        notification.Log.Add("alpha");
        return Task.CompletedTask;
    }
}

public sealed record ModuleOrderNote(List<string> Log) : INotification;

// Orders 3 and 1 live here, order 2 lives in the Alpha assembly, and 3 is declared before 1.
[HandlerOrder(3)]
public sealed class ZetaOrder3DeclaredFirst : INotificationHandler<ModuleOrderNote>
{
    public Task Handle(ModuleOrderNote notification, CancellationToken cancellationToken)
    {
        notification.Log.Add("zeta:3");
        return Task.CompletedTask;
    }
}

[HandlerOrder(1)]
public sealed class ZetaOrder1DeclaredSecond : INotificationHandler<ModuleOrderNote>
{
    public Task Handle(ModuleOrderNote notification, CancellationToken cancellationToken)
    {
        notification.Log.Add("zeta:1");
        return Task.CompletedTask;
    }
}
