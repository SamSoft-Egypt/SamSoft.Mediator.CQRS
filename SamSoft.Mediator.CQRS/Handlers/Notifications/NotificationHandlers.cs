namespace SamSoft.Mediator.CQRS.Handlers.Notifications;

internal interface INotificationPublisher
{
    Task Publish(
        IEnumerable<NotificationHandlerExecutor> handlerExecutors,
        INotification notification,
        CancellationToken cancellationToken);
}

/// <summary>
/// Publishes notifications using per-type <see cref="NotificationPublishStrategyAttribute"/> or the configured default
/// strategy.
/// </summary>
internal sealed class StrategyAwareNotificationPublisher(NotificationPublishStrategy defaultStrategy)
    : INotificationPublisher
{
    private static readonly ConcurrentDictionary<Type, NotificationPublishStrategy?> AttributeCache = new();

    public Task Publish(
        IEnumerable<NotificationHandlerExecutor> handlerExecutors,
        INotification notification,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(handlerExecutors);
        ArgumentNullException.ThrowIfNull(notification);
        cancellationToken.ThrowIfCancellationRequested();

        var strategy = ResolveStrategy(notification.GetType());
        return strategy == NotificationPublishStrategy.Sequential
            ? PublishSequentialAsync(handlerExecutors, notification, cancellationToken)
            : PublishParallelAsync(handlerExecutors, notification, cancellationToken);
    }

    private NotificationPublishStrategy ResolveStrategy(Type notificationType)
    {
        var attributed = AttributeCache.GetOrAdd(
            notificationType,
            static type => type.GetCustomAttribute<NotificationPublishStrategyAttribute>()?.Strategy);

        return attributed ?? defaultStrategy;
    }

    private static async Task PublishSequentialAsync(
        IEnumerable<NotificationHandlerExecutor> handlerExecutors,
        INotification notification,
        CancellationToken cancellationToken)
    {
        foreach (var handler in handlerExecutors)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await handler.HandlerCallback(notification, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task PublishParallelAsync(
        IEnumerable<NotificationHandlerExecutor> handlerExecutors,
        INotification notification,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Handlers arrive sorted by order; run each same-order group in parallel, groups one after another.
        foreach (var group in handlerExecutors.GroupBy(h => h.Order))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await PublishGroupParallelAsync(group, notification, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task PublishGroupParallelAsync(
        IEnumerable<NotificationHandlerExecutor> handlerExecutors,
        INotification notification,
        CancellationToken cancellationToken)
    {
        // Handlers in the group share a linked token: the first fault cancels the siblings.
        using var groupCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var faults = new ConcurrentQueue<Exception>();
        var tasks = new List<Task>();
        foreach (var handler in handlerExecutors)
        {
            // InvokeHandler captures synchronous throws so earlier handlers are still awaited and aggregated.
            tasks.Add(InvokeHandler(handler, notification, groupCts, faults));
        }

        if (tasks.Count == 0)
        {
            return;
        }

        await Task.WhenAll(tasks).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        // Faults include any exception that is not cancellation of the group token, so a handler's own
        // OperationCanceledException (for example its private timeout) is reported, not swallowed.
        // Siblings canceled by the group token are a consequence of the faults, not extra errors.
        var errors = faults.ToList();
        if (errors.Count == 1)
        {
            throw errors[0];
        }

        if (errors.Count > 1)
        {
            throw new AggregateException(errors);
        }

        // No faults: the only remaining cause is cancellation of the caller's token.
        cancellationToken.ThrowIfCancellationRequested();
        if (tasks.Any(static t => t.IsCanceled))
        {
            throw new OperationCanceledException(cancellationToken);
        }
    }

    private static async Task InvokeHandler(
        NotificationHandlerExecutor handler,
        INotification notification,
        CancellationTokenSource groupCts,
        ConcurrentQueue<Exception> faults)
    {
        try
        {
            await handler.HandlerCallback(notification, groupCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException ex)
            when (groupCts.IsCancellationRequested && ex.CancellationToken == groupCts.Token)
        {
            // Genuine cancellation of the group token (caller cancelled, or a sibling faulted).
            throw;
        }
        catch (Exception ex)
        {
            // Any other exception, including a foreign OperationCanceledException, is a fault.
            faults.Enqueue(ex);
            await groupCts.CancelAsync().ConfigureAwait(false);
        }
    }
}

internal abstract class NotificationHandlerWrapper
{
    public abstract Task Handle(
        INotification notification,
        IServiceProvider serviceProvider,
        Func<IEnumerable<NotificationHandlerExecutor>, INotification, CancellationToken, Task> publish,
        CancellationToken cancellationToken);
}

internal sealed class NotificationHandlerWrapperImplementation<TNotification> : NotificationHandlerWrapper
    where TNotification : INotification
{
    // null = the concrete handler class has no [HandlerOrder] (distinct from any int, including 0 and int.MaxValue).
    private static readonly ConcurrentDictionary<Type, int?> OrderCache = new();

    public override Task Handle(
        INotification notification,
        IServiceProvider serviceProvider,
        Func<IEnumerable<NotificationHandlerExecutor>, INotification, CancellationToken, Task> publish,
        CancellationToken cancellationToken)
    {
        // Sort key: ordered handlers first by Order, then unordered ones. OrderBy is stable, so ties keep
        // registration order.
        var handlers = serviceProvider
            .GetServices<INotificationHandler<TNotification>>()
            .Select(h => new NotificationHandlerExecutor(
                (n, ct) => h.Handle((TNotification)n, ct),
                OrderCache.GetOrAdd(
                    h.GetType(),
                    static type => type.GetCustomAttribute<HandlerOrderAttribute>(inherit: false)?.Order)))
            .OrderBy(e => e.Order.HasValue ? 0 : 1)
            .ThenBy(e => e.Order ?? 0)
            .ToList();

        return publish(handlers, notification, cancellationToken);
    }
}

internal sealed class NotificationHandlerExecutor(
    Func<INotification, CancellationToken, Task> handlerCallback,
    int? order = null)
{
    public Func<INotification, CancellationToken, Task> HandlerCallback { get; } = handlerCallback;

    /// <summary>The handler's [HandlerOrder] value, or null when the attribute is absent.</summary>
    public int? Order { get; } = order;
}
