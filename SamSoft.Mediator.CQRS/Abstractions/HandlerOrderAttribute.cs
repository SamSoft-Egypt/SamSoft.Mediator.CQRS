namespace SamSoft.Mediator.CQRS.Abstractions;

/// <summary>
/// Specifies the execution order of a notification handler relative to other handlers of the same notification.
/// Lower values run first. Handlers without this attribute run last, in registration order.
/// With the Sequential strategy, handlers run one after another in order. With the Parallel strategy, handlers that
/// share the same order run concurrently, and each order group starts only after the previous group has completed
/// successfully (a failure in a group prevents later groups from running).
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false, AllowMultiple = false)]
public sealed class HandlerOrderAttribute(int order) : Attribute
{
    public int Order { get; } = order;
}
