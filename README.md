# SamSoft.Mediator.CQRS

A high-performance .NET CQRS mediator inspired by MediatR, with Result-typed commands/queries, pipeline behaviors, and Microsoft.Extensions.DependencyInjection integration.

**Current version:** 1.7.1 · **Targets:** `net8.0;net9.0;net10.0` · **License:** MIT

---

## Features

- CQRS abstractions for commands, queries, and notifications
- Automatic handler and FluentValidation discovery from assemblies
- Open-generic pipeline behaviors (logging, validation, timeout, pre/post processors)
- Notification publish strategies: **Parallel** (default) and **Sequential**
- Configurable mediator lifetime (`Scoped` by default)
- Cached request wrappers for low-overhead dispatch
- Ordered notification handlers with `[HandlerOrder]`

---

## How it compares to MediatR

| | SamSoft.Mediator.CQRS | MediatR |
|---|---|---|
| License | MIT | See MediatR's current license terms |
| Request model | Separate `ICommand`, `ICommand<T>`, `IQuery<T>` | Single `IRequest<T>` |
| Handler result | `Result` / `Result<T>` (from `SamSoft.Common`) | Whatever you return |
| Validation | Built-in FluentValidation behavior; returns `Result.Failure`, never throws | Write your own behavior |
| Timeout / logging | Built-in, opt-in behaviors | Write your own behavior |
| Pre/post processors | Yes | Yes |
| Notification strategies | Parallel or Sequential, per type via attribute | Foreach or `Task.WhenAll` publisher |
| Notification handler ordering | `[HandlerOrder]` | Not built in |
| Streaming (`IStreamRequest`) | Not yet (see [ROADMAP](ROADMAP.md)) | Yes |
| Exception handlers/actions | Not yet (see [ROADMAP](ROADMAP.md)) | Yes |

The one trade-off to know up front: handlers return `Result` from the `SamSoft.Common` package, so that package becomes a dependency of your handlers and API layer.

---

## Install

```bash
dotnet add package SamSoft.Mediator.CQRS
```

---

## Registration

There is **one** entry point: `AddMediatorService`. Configure everything through `MediatorOptions`.

### Recommended (full control)

```csharp
services.AddLogging(); // required if you enable logging behaviors

services.AddMediatorService(options =>
{
    // 1) Where to find handlers / FluentValidation validators
    options.RegisterServicesFromAssembly(typeof(MyHandler).Assembly);
    // options.RegisterServicesFromAssemblies(asm1, asm2);

    // 2) Mediator DI lifetime
    options.Lifetime = ServiceLifetime.Scoped; // Scoped | Singleton | Transient

    // 3) Notifications
    options.DefaultNotificationPublishStrategy = NotificationPublishStrategy.Parallel;

    // 4) Built-in pipeline behaviors (all false by default)
    options.RegisterTimeoutBehavior = true;
    options.RegisterPrePostProcessorBehavior = true;
    options.RegisterValidationBehavior = true;
    options.RegisterLoggingBehavior = true;

    // 5) Timeout duration (used when RegisterTimeoutBehavior = true)
    options.TimeoutSettings.Timeout = TimeSpan.FromSeconds(10);

    // 6) Custom open-generic pipeline / processors
    options.AddOpenBehavior(typeof(AdvancedLoggingBehavior<,>));
    options.AddRequestPreProcessor(typeof(MyPreProcessor<>));
    options.AddRequestPostProcessor(typeof(MyPostProcessor<,>));
});
```

### Convenience overload

Scans assemblies and turns **timeout + pre/post** on (validation/logging stay off unless you use the options overload):

```csharp
services.AddMediatorService(typeof(MyHandler).Assembly);
// or, scan the calling assembly:
services.AddMediatorService(); // scans the calling assembly (your app/test project)
```

Prefer an explicit assembly in libraries and shared helpers (where `GetCallingAssembly()` may not be your handlers assembly):

```csharp
services.AddMediatorService(typeof(MyHandler).Assembly);
```

### Manual handlers (no assembly scan)

```csharp
services.AddMediatorService(options =>
{
    options.RegisterHandlersFromCallingAssembly = false;
    // Register handlers yourself:
    // services.AddTransient<ICommandHandler<MyCommand, string>, MyHandler>();
});
```

---

## `MediatorOptions` reference

Every property below is applied by `AddMediatorService`.

### Core

| Option | Default | How to use |
|--------|---------|------------|
| `Lifetime` | `Scoped` | DI lifetime for `IMediator`. Use `Scoped` in ASP.NET Core. |
| `DefaultNotificationPublishStrategy` | `Parallel` | Default for `Publish` when the notification has no `[NotificationPublishStrategy]`. |
| `TimeoutSettings.Timeout` | `5 seconds` | Max duration for `TimeoutBehavior`. Only meaningful when `RegisterTimeoutBehavior = true`. |

### Assembly scanning

| Option / method | Default | How to use |
|-----------------|---------|------------|
| `RegisterServicesFromAssembly(assembly)` | — | Scan one assembly for handlers + FluentValidation validators. |
| `RegisterServicesFromAssemblies(...)` | — | Scan several assemblies. |
| `AssembliesToRegister` | empty | List filled by the methods above (usually you don’t edit it directly). |
| `RegisterHandlersFromCallingAssembly` | `true` | If no assemblies were registered, scan the **calling** assembly. Set `false` when you register handlers manually. |

**Notes**

- Scanning registers command/query/notification handlers and FluentValidation validators.
- **One** command/query handler per request type — duplicates throw at registration.
- **Many** notification handlers per notification type are allowed.

### Built-in pipeline flags

All default to `false` (opt-in).

| Option | Registers | When to enable |
|--------|-----------|----------------|
| `RegisterTimeoutBehavior` | `TimeoutBehavior<,>` | Cancel long-running handlers after `TimeoutSettings.Timeout`. |
| `RegisterPrePostProcessorBehavior` | `PrePostProcessorBehavior<,>` | Run `IRequestPreProcessor<>` / `IRequestPostProcessor<,>` around the handler. |
| `RegisterValidationBehavior` | `ValidationBehavior<,>` | Run FluentValidation; failures return `Result.Failure` (not exceptions). |
| `RegisterLoggingBehavior` | `LoggingPipelineBehavior<,>` | Log request type + duration; **payloads only at Debug**. |

#### Pipeline order

When Timeout + PrePost + Validation + Logging are all enabled:

```text
Timeout (outer)
  → PrePost
    → Validation
      → Logging
        → handler
```

Behaviors you add with `AddOpenBehavior` **inside** `configure` are registered **before** those builtins, so they sit **outside** (first custom = outermost).

### Custom behaviors and processors

| Method | Registers | Example |
|--------|-----------|---------|
| `AddOpenBehavior(typeof(MyBehavior<,>))` | Open-generic `IPipelineBehavior<,>` | Auth, caching, transaction, `AdvancedLoggingBehavior<,>` |
| `AddRequestPreProcessor(typeof(MyPre<>))` | Open-generic `IRequestPreProcessor<>` | Normalize input, load tenant |
| `AddRequestPostProcessor(typeof(MyPost<,>))` | Open-generic `IRequestPostProcessor<,>` | Publish domain events after success |

You can also call `services.AddOpenBehavior(...)` / `services.AddPipelineBehaviors(...)` after `AddMediatorService`.

---

## Commands, queries, and notifications

```csharp
public sealed class CreateUserCommand : ICommand<string> { /* ... */ }

internal sealed class CreateUserHandler : ICommandHandler<CreateUserCommand, string>
{
    public Task<Result<string>> Handle(CreateUserCommand command, CancellationToken cancellationToken)
        => Task.FromResult(Result.Success("created"));
}

var result = await mediator.Send(new CreateUserCommand());

public sealed class UserCreatedNotification : INotification { /* ... */ }

[NotificationPublishStrategy(NotificationPublishStrategy.Sequential)]
public sealed class OrderedEvent : INotification { /* ... */ }

await mediator.Publish(new UserCreatedNotification());
```

Handlers always return `Result` / `Result<T>` from `SamSoft.Common`.

### Notification strategies

| Strategy | Behavior |
|----------|----------|
| `Parallel` (default) | Handlers run concurrently via `Task.WhenAll`; faults and cancellations are surfaced |
| `Sequential` | Handlers run one-by-one; stops on first exception; honors caller cancellation between handlers |

```csharp
// App-wide default
options.DefaultNotificationPublishStrategy = NotificationPublishStrategy.Sequential;

// Or per notification type
[NotificationPublishStrategy(NotificationPublishStrategy.Parallel)]
public sealed class FanOutEvent : INotification;
```

### Ordering notification handlers

When one handler depends on another having finished, mark handlers with `[HandlerOrder(n)]`. Lower values run first; handlers without the attribute run last, in registration order.

```csharp
[HandlerOrder(1)]
internal sealed class SaveAuditHandler : INotificationHandler<OrderPlaced> { /* ... */ }

[HandlerOrder(2)] // starts only after SaveAuditHandler has completed
internal sealed class SendEmailHandler : INotificationHandler<OrderPlaced> { /* ... */ }
```

**Sort key** (per notification type, ascending):

1. Handlers with `[HandlerOrder]`, by `Order`. Any `int` is valid; `0` and negative values are normal orders, and `int.MaxValue` still runs before unordered handlers.
2. Handlers without the attribute, after every ordered handler. A missing attribute means "no order"; it is not the same as `0`.
3. **Tie-break:** within the same position, registration order. That is the assembly list passed to `RegisterServicesFromAssemblies` (in the order given), then the types of each assembly in declaration order (compiler metadata order, stable for a given build). Class, namespace and file names are never used. Duplicate order values form one group and are not an error.

**Publish strategy and order compose.** `[NotificationPublishStrategy]` on the notification picks Parallel or Sequential; `[HandlerOrder]` on the handler picks the group. The default stays `Parallel`.

- `Sequential`: one handler at a time; the next starts only after the current one completed. Handlers sharing an order run in registration order.
- `Parallel`: handlers sharing an order run concurrently, and the unordered handlers form one trailing group that also runs concurrently. The next group starts only after every handler in the current group has completed successfully.
- **Failure:** if a handler throws, later groups do not start. Under `Parallel`, the other handlers in the failing group are cancelled through the token they receive, the mediator waits for them, and the faults of that group are surfaced together: one fault is rethrown as itself (the same as Sequential and `await Task.WhenAll`), two or more arrive as one `AggregateException`. Earlier groups have already finished and are **not** rolled back; if you need one transaction, wrap the `Publish` call yourself.
- **Cancellation:** the caller's `CancellationToken` is checked before each handler (Sequential) and each group (Parallel); cancellation surfaces as `OperationCanceledException`.

**Where the attribute is read.** From the concrete class registered as `INotificationHandler<T>`. `[HandlerOrder]` is not inherited, so a derived handler does not take its base class's order. A class that handles two notification types has the same order for both; prefer one notification type per handler class.

> **Shared database context:** if your handlers share one database context (for example one `DbContext` instance), set `NotificationPublishStrategy.Sequential` (as the app default, or on that notification). Parallel handlers in the same order group run concurrently and such contexts are not thread-safe. The package default remains `Parallel`.

---

## Pipeline behaviors (custom)

```csharp
public sealed class MyBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
{
    public async Task<TResponse> Handle(
        TRequest request,
        HandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        // before
        // Prefer next(cancellationToken). next() is also safe: it keeps this stage's token
        // (so timeouts / caller cancellation still reach the handler).
        var response = await next(cancellationToken);
        // after
        return response;
    }
}
```

```csharp
options.AddOpenBehavior(typeof(MyBehavior<,>));
// or
services.AddOpenBehavior(typeof(MyBehavior<,>));
```

### Built-in behavior details

| Behavior | Notes |
|----------|--------|
| `ValidationBehavior<,>` | FluentValidation for **commands and queries**; failures → `Result.Failure` with `Error.Metadata` as `PropertyName → string[]` |
| `TimeoutBehavior<,>` | Linked `CancellationTokenSource` + `CancelAfter`; maps timeout to `TimeoutException` |
| `PrePostProcessorBehavior<,>` | Runs registered pre-processors, then handler, then post-processors |
| `LoggingPipelineBehavior<,>` | Type/duration at Information; property dump at Debug |
| `AdvancedLoggingBehavior<,>` | Structured logs; full `{@Request}` / `{@Response}` only at Debug |

Prefer `Microsoft.Extensions.Logging.ILogger<T>`. `IMediatorLogger` is obsolete and unused by `Mediator`.

### Handling validation failures in your API

Validation does **not** throw. Check `Result` after `Send`:

```csharp
var result = await mediator.Send(new CreateUserCommand());
if (result.IsFailure &&
    ValidationErrors.TryGet(result.Error, out var fieldErrors))
{
    // result.Error.Code == ValidationBehaviorConstants.ValidationFailureErrorCode
    // fieldErrors: PropertyName + ErrorMessage
    // map to 400 / ApiEnvelope
}
```

---

## End-to-end ASP.NET Core example

```csharp
builder.Services.AddLogging();
builder.Services.AddMediatorService(options =>
{
    options.Lifetime = ServiceLifetime.Scoped;
    options.RegisterServicesFromAssembly(typeof(CreateUserHandler).Assembly);

    options.RegisterValidationBehavior = true;
    options.RegisterTimeoutBehavior = true;
    options.TimeoutSettings.Timeout = TimeSpan.FromSeconds(15);

    options.RegisterPrePostProcessorBehavior = true;
    options.AddRequestPreProcessor(typeof(CorrelationPreProcessor<>));

    options.RegisterLoggingBehavior = true; // keep log level Information in prod
});

// In a minimal API / controller:
app.MapPost("/users", async (CreateUserCommand cmd, ISender sender, CancellationToken ct) =>
{
    var result = await sender.Send(cmd, ct);
    if (result.IsFailure && ValidationErrors.TryGet(result.Error, out var errors))
        return Results.BadRequest(errors);

    if (result.IsFailure)
        return Results.Problem(result.Error.Message);

    return Results.Ok(result.Value);
});
```

---

## Migrating from MediatR

The concepts map one-to-one; the main change is that handlers return a `Result`.

| MediatR | SamSoft.Mediator.CQRS |
|---------|-----------------------|
| `IRequest<T>` that changes state | `ICommand<T>` (or `ICommand` when there is no value) |
| `IRequest<T>` that only reads | `IQuery<T>` |
| `IRequestHandler<TReq, T>` | `ICommandHandler<TCmd, T>` / `IQueryHandler<TQuery, T>` |
| Handler returns `T` | Handler returns `Result<T>` |
| `IMediator` / `ISender` / `IPublisher` | Same names (`SamSoft.Mediator.CQRS.Abstractions`) |
| `INotification` / `INotificationHandler<T>` | Same names, same shape |
| `IPipelineBehavior<,>` with `RequestHandlerDelegate<T> next` | `IPipelineBehavior<,>` with `HandlerDelegate<T> next`; call `next(cancellationToken)` |
| `IRequestPreProcessor<>` / `IRequestPostProcessor<,>` | Same names |
| `services.AddMediatR(cfg => ...)` | `services.AddMediatorService(options => ...)` |
| `cfg.RegisterServicesFromAssembly(asm)` | `options.RegisterServicesFromAssembly(asm)` |
| `cfg.AddOpenBehavior(typeof(B<,>))` | `options.AddOpenBehavior(typeof(B<,>))` |
| Validation behavior you wrote | `options.RegisterValidationBehavior = true` |

**Before (MediatR)**

```csharp
public record CreateUser(string Name) : IRequest<Guid>;

public class CreateUserHandler : IRequestHandler<CreateUser, Guid>
{
    public Task<Guid> Handle(CreateUser request, CancellationToken ct)
        => Task.FromResult(Guid.NewGuid());
}

services.AddMediatR(cfg => cfg.RegisterServicesFromAssemblyContaining<CreateUserHandler>());
```

**After (SamSoft.Mediator.CQRS)**

```csharp
public record CreateUser(string Name) : ICommand<Guid>;

public class CreateUserHandler : ICommandHandler<CreateUser, Guid>
{
    public Task<Result<Guid>> Handle(CreateUser command, CancellationToken ct)
        => Task.FromResult(Result.Success(Guid.NewGuid()));
}

services.AddMediatorService(o => o.RegisterServicesFromAssembly(typeof(CreateUserHandler).Assembly));
```

Calling code changes from "catch exceptions" to "check the result":

```csharp
var result = await sender.Send(new CreateUser("Sam"), ct);
if (result.IsFailure) { /* result.Error.Code / Message */ }
var id = result.Value;
```

**Things to check when migrating**

- Pick `ICommand<T>` or `IQuery<T>` for each request; validation applies to both.
- Handlers that threw exceptions for expected failures should return `Result.Failure(...)` instead.
- Behaviors: the `next` delegate takes a `CancellationToken`.
- Notification publishing defaults to `Parallel`; set `DefaultNotificationPublishStrategy = Sequential` to match MediatR's default sequential behavior.
- Not available yet: `IStreamRequest` and `IRequestExceptionHandler` equivalents (see [ROADMAP](ROADMAP.md)).

---

## Benchmarks

BenchmarkDotNet 0.15.8, .NET 10.0.16, X64 RyuJIT (AVX2), default job. Both libraries use record requests, a Transient mediator, and sequential notification publishing. MediatR 12.5.0 is the baseline.

| Scenario | MediatR | SamSoft | Ratio | Allocated (MediatR → SamSoft) |
|----------|---------|---------|-------|-------------------------------|
| `Send` (bare) | 364.8 ns | 360.4 ns | 0.99 | 272 B → 304 B |
| `Send` + one pass-through behavior | 473.7 ns* | 750.9 ns | 1.74* | 512 B → 640 B |
| `Publish` (2 handlers) | 612.4 ns | 1,174.5 ns | 1.92 | 464 B → 888 B |

\* The MediatR behavior run was bimodal (high variance), so treat that ratio as indicative only.

**Reading the results honestly:** a bare `Send` is on par with MediatR. Pipeline behaviors and notification publishing currently cost more than MediatR in time and allocations, which is where optimization work is planned. SamSoft's `Send` also does extra work by design (it returns a `Result`). Run the project yourself: `dotnet run -c Release --project SamSoft.Mediator.CQRS.Benchmark`.

Figures from the in-repo BenchmarkDotNet project; re-run after upgrades for current numbers.

---

## CI / CD

| Workflow | Trigger | What it does |
|----------|---------|--------------|
| [CI](.github/workflows/ci.yml) | Push / PR to `main` | Restore, build, test (net8/9/10), pack (Ubuntu + Windows) |
| [CD](.github/workflows/cd.yml) | Tag `v*.*.*`, GitHub Release, or manual | Test, pack, publish to NuGet.org, attach assets to the GitHub Release |

### Publish a release

```bash
# 1. Bump Version in SamSoft.Mediator.CQRS.csproj (optional if CD overrides from tag)
# 2. Commit, then tag and push:
git tag v1.6.0
git push origin v1.6.0
```

### One-time NuGet setup (Trusted Publishing)

1. On [nuget.org](https://www.nuget.org/) → account → **Trusted Publishing**, add a policy:
   - Repository owner: `hakimsameh`
   - Repository: `SamSoft.Mediator.CQRS`
   - Workflow file: `cd.yml`
2. In GitHub → **Settings → Secrets and variables → Actions**, add:
   - `NUGET_USER` — your nuget.org **username** (profile name, not email)

Alternatively, set `NUGET_API_KEY` (classic API key). CD uses Trusted Publishing when available, then falls back to `NUGET_API_KEY`.

Manual dry-run (pack only): Actions → **CD** → **Run workflow** → leave **dry_run** checked.

---

## License

MIT — see [LICENSE.txt](SamSoft.Mediator.CQRS/LICENSE.txt).

Contact: [hakimsameh70@gmail.com](mailto:hakimsameh70@gmail.com)
