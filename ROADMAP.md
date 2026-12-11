# Roadmap

Plans are tentative and ordered by value to users, not by date. Feedback and issues shape the order.

## 1.7.x: polish (no new concepts)

- Notification handler ordering with `[HandlerOrder]` (shipped in 1.7.0)
- Fair, reproducible benchmark vs MediatR (equal handlers/lifetimes, behaviors on/off, notifications)
- Timeout behavior: option to return `Result.Failure` instead of throwing `TimeoutException`
- Docs: "Migrating from MediatR" guide and feature comparison

## 1.8: exception handling

- Pipeline stage that converts unhandled exceptions to `Result.Failure` (opt-in)
- Per-exception-type handlers, similar in spirit to MediatR's `IRequestExceptionHandler`
- Decision needed: which exceptions are mapped and which still propagate (cancellation never mapped)

## 1.9: streaming

- `IStreamQuery<T>` / `IStreamQueryHandler<,>` returning `IAsyncEnumerable<T>`
- `ISender.CreateStream(...)` and stream pipeline behaviors
- Decision needed: how `Result` fits a stream (failure before first item vs per item)

## 2.0 (breaking changes allowed)

- Public, replaceable `INotificationPublisher`
- Dynamic `Send(object)` / `Publish(object)`
- Remove obsolete `IMediatorLogger` / `ConsoleMediatorLogger`
- Evaluate source-generated dispatch to remove reflection and static caches

## Not planned (for now)

- Reproducing MediatR's single `IRequest<T>` model. The command/query split is intentional.
