# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Overview

`SamSoft.Mediator.CQRS` is a MediatR-style NuGet library: Result-typed commands/queries (`Result` / `Result<T>` from `SamSoft.Common`), notifications, open-generic pipeline behaviors, FluentValidation, and `Microsoft.Extensions.DependencyInjection` integration. The library multi-targets `net8.0;net9.0;net10.0`. `README.md` is the user-facing API reference and is also packed into the NuGet package, so keep it accurate when behavior or options change.

## Commands

```bash
dotnet restore SamSoft.Mediator.CQRS.sln
dotnet build SamSoft.Mediator.CQRS.sln -c Release
# CI runs tests once per TFM:
dotnet test SamSoft.Mediator.CQRS.Tests/SamSoft.Mediator.CQRS.Tests.csproj -c Release --framework net9.0
# single test / class:
dotnet test SamSoft.Mediator.CQRS.Tests --framework net9.0 --filter "FullyQualifiedName~TimeoutBehaviorTests"
dotnet pack SamSoft.Mediator.CQRS/SamSoft.Mediator.CQRS.csproj -c Release --output artifacts -p:GeneratePackageOnBuild=false
```

Other projects: `...Benchmark` (BenchmarkDotNet vs MediatR), `...ConsoleAppDemo`, and `...Tests.DuplicateHandlers` (a separate assembly containing two handlers for one request, used to test that registration throws).

Version is set in `SamSoft.Mediator.CQRS.csproj` (`Version`, `AssemblyVersion`, `FileVersion`) and mirrored in the README "Current version" line. There is no CD workflow: releases are packed and pushed to NuGet manually.

## Architecture

- **Single registration entry point**: `ServiceCollectionExtensions.AddMediatorService`, configured via `MediatorOptions`. `ApplyMediatorOptions` scans assemblies for handlers (`RegisterHandlers`) and FluentValidation validators, then registers behaviors, processors, `TimeoutSettings`, `INotificationPublisher`, and `IMediator`/`ISender`/`IPublisher`. `Assembly.GetCallingAssembly()` must be captured in the public method (hence `[MethodImpl(NoInlining)]`) before any other call.
- **Duplicate handlers**: command/query handler interfaces are "unique"; a second implementation throws `InvalidOperationException` at registration. Notification handlers are multi-registered.
- **Dispatch** (`Mediator.cs`): `Send` resolves a cached, static `ConcurrentDictionary<Type, RequestHandlerBase>` of `RequestHandlerWrapperImplementation<TRequest,TResponse>` (created via reflection per request type), which builds the pipeline per call. Notifications use an analogous `NotificationHandlerWrapper` cache plus an `INotificationPublisher` (`StrategyAwareNotificationPublisher`) that picks Parallel vs Sequential, overridable per type with `[NotificationPublishStrategy]`.
- **Pipeline ordering**: behaviors are resolved as `IEnumerable<IPipelineBehavior<,>>`, reversed, and aggregated, so the **first registered is outermost**. Built-ins are appended in the order Timeout → PrePost → Validation → Logging, *after* any custom behaviors added in `configure`.
- **Cancellation token semantics** (`RequestHandlerWrapperImplementation`): `HandlerDelegate.next()` may be called without a token; a default token falls back to the current stage's token, while an explicit token (e.g. timeout CTS) replaces it. Past bugs involved hangs and lost tokens here, so preserve this when touching the pipeline.
- **Validation** returns `Result.Failure` (never throws) with errors in `Error.Metadata`; read via `ValidationErrors.TryGet`. Validators from a shared `ValidationContext` must not duplicate failures (earlier bug).
- `IMediatorLogger` / `ConsoleMediatorLogger` are obsolete; use `ILogger<T>`.

## Tests

xUnit project `SamSoft.Mediator.CQRS.Tests` (has `InternalsVisibleTo`). Tests that touch the static handler caches or global state use `NonParallelCollection`. Test helpers/fixtures live in `TestObjects/` and `TestServiceFactory.cs`. Bug fixes in this repo come with a focused regression test (see recent commits).

## Working rules

- Ask before assuming when the ambiguity would change the outcome (public API, behavior, scope).
  For small details, pick the obvious option and state the assumption.
- Make the smallest change that does what was asked. No unrequested refactors, renames,
  formatting, or extra abstractions. Mention unrelated problems instead of fixing them.
- Don't say "done" until the relevant tests have run:
  `dotnet test SamSoft.Mediator.CQRS.Tests --framework net9.0`. Report failures as they are.
  Bug fixes get a regression test.

## Repo conventions

`.cursor/rules/safe-pull-request-repair.mdc` applies to PR repair work: smallest safe fix on the existing PR branch, add a regression test, run it before claiming green, and don't commit/push unless asked. Never run `git reset --hard`, `git clean -fd`, force-push, or `git rebase` automatically. (The rule mentions `master` and "TourFlow"; this repo's base branch is `main`.)
