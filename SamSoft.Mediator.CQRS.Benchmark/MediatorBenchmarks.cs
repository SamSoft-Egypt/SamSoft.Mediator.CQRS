using BenchmarkDotNet.Attributes;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using SamSoft.Common.Results;
using SamSoft.Mediator.CQRS.Abstractions;

namespace SamSoft.Mediator.CQRS.Benchmark;

/// <summary>
/// Compares like with like: same request shape (record), same handler work, Transient mediator on both sides,
/// sequential notification publishing on both sides (MediatR's default is sequential).
/// The only intended difference is SamSoft's Result wrapper, which is part of the library's contract.
/// MediatR is the baseline in each category, so the "Ratio" column is relative to it.
/// </summary>
[MemoryDiagnoser(true)]
[CategoriesColumn]
[GroupBenchmarksBy(BenchmarkDotNet.Configs.BenchmarkLogicalGroupRule.ByCategory)]
public class MediatorBenchmarks
{
    private Abstractions.IMediator _samSoft = null!;
    private Abstractions.IMediator _samSoftWithBehavior = null!;
    private MediatR.IMediator _mediatR = null!;
    private MediatR.IMediator _mediatRWithBehavior = null!;

    [GlobalSetup]
    public void Setup()
    {
        _samSoft = BuildSamSoft(withBehavior: false);
        _samSoftWithBehavior = BuildSamSoft(withBehavior: true);
        _mediatR = BuildMediatR(withBehavior: false);
        _mediatRWithBehavior = BuildMediatR(withBehavior: true);
    }

    private static Abstractions.IMediator BuildSamSoft(bool withBehavior)
    {
        var services = new ServiceCollection();
        services.AddMediatorService(options =>
        {
            // Handlers in this assembly are discovered by the scan (no manual registration needed).
            options.RegisterHandlersFromCallingAssembly = true;
            options.Lifetime = ServiceLifetime.Transient;
            options.DefaultNotificationPublishStrategy = NotificationPublishStrategy.Sequential;
            options.RegisterTimeoutBehavior = false;
            options.RegisterPrePostProcessorBehavior = false;
            options.RegisterValidationBehavior = false;
            options.RegisterLoggingBehavior = false;

            if (withBehavior)
            {
                options.AddOpenBehavior(typeof(SamSoftPassThroughBehavior<,>), ServiceLifetime.Transient);
            }
        });

        return services.BuildServiceProvider().GetRequiredService<Abstractions.IMediator>();
    }

    private static MediatR.IMediator BuildMediatR(bool withBehavior)
    {
        var services = new ServiceCollection();
        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssemblyContaining<MediatRCommandHandler>();
            cfg.Lifetime = ServiceLifetime.Transient;

            if (withBehavior)
            {
                cfg.AddOpenBehavior(typeof(MediatRPassThroughBehavior<,>));
            }
        });

        return services.BuildServiceProvider().GetRequiredService<MediatR.IMediator>();
    }

    // ---- Send: bare ----

    [BenchmarkCategory("Send"), Benchmark(Baseline = true)]
    public Task<string> MediatR_Send()
        => _mediatR.Send(new MediatRCommand("foo"));

    [BenchmarkCategory("Send"), Benchmark]
    public Task<Result<string>> SamSoft_Send()
        => _samSoft.Send(new SamSoftCommand("foo"));

    // ---- Send: one pass-through pipeline behavior ----

    [BenchmarkCategory("Send+Behavior"), Benchmark(Baseline = true)]
    public Task<string> MediatR_Send_WithBehavior()
        => _mediatRWithBehavior.Send(new MediatRCommand("foo"));

    [BenchmarkCategory("Send+Behavior"), Benchmark]
    public Task<Result<string>> SamSoft_Send_WithBehavior()
        => _samSoftWithBehavior.Send(new SamSoftCommand("foo"));

    // ---- Publish: two handlers, sequential ----

    [BenchmarkCategory("Publish"), Benchmark(Baseline = true)]
    public Task MediatR_Publish()
        => _mediatR.Publish(new MediatRNotification("foo"));

    [BenchmarkCategory("Publish"), Benchmark]
    public Task SamSoft_Publish()
        => _samSoft.Publish(new SamSoftNotification("foo"));
}

// ---- SamSoft types ----

public sealed record SamSoftCommand(string Value) : ICommand<string>;

public sealed class SamSoftCommandHandler : ICommandHandler<SamSoftCommand, string>
{
    public Task<Result<string>> Handle(SamSoftCommand command, CancellationToken cancellationToken = default)
        => Task.FromResult(Result.Success(command.Value + "_handled"));
}

public sealed record SamSoftNotification(string Value) : Abstractions.INotification;

public sealed class SamSoftNotificationHandlerA : Abstractions.INotificationHandler<SamSoftNotification>
{
    public Task Handle(SamSoftNotification notification, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}

public sealed class SamSoftNotificationHandlerB : Abstractions.INotificationHandler<SamSoftNotification>
{
    public Task Handle(SamSoftNotification notification, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}

public sealed class SamSoftPassThroughBehavior<TRequest, TResponse> : Abstractions.IPipelineBehavior<TRequest, TResponse>
{
    public Task<TResponse> Handle(
        TRequest request,
        HandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
        => next(cancellationToken);
}

// ---- MediatR types ----

public sealed record MediatRCommand(string Value) : IRequest<string>;

public sealed class MediatRCommandHandler : IRequestHandler<MediatRCommand, string>
{
    public Task<string> Handle(MediatRCommand request, CancellationToken cancellationToken)
        => Task.FromResult(request.Value + "_handled");
}

public sealed record MediatRNotification(string Value) : MediatR.INotification;

public sealed class MediatRNotificationHandlerA : MediatR.INotificationHandler<MediatRNotification>
{
    public Task Handle(MediatRNotification notification, CancellationToken cancellationToken)
        => Task.CompletedTask;
}

public sealed class MediatRNotificationHandlerB : MediatR.INotificationHandler<MediatRNotification>
{
    public Task Handle(MediatRNotification notification, CancellationToken cancellationToken)
        => Task.CompletedTask;
}

public sealed class MediatRPassThroughBehavior<TRequest, TResponse> : MediatR.IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
        => next();
}
