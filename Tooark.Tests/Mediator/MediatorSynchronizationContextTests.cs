using Microsoft.Extensions.DependencyInjection;
using Tooark.Mediator.Abstractions;
using Tooark.Mediator.Enums;
using Tooark.Mediator.Handlers;
using Tooark.Mediator.Options;

namespace Tooark.Tests.Mediator;

/// <summary>
/// Testes do contexto de sincronização de quem publica, que o mediador mantém para os handlers da aplicação.
/// </summary>
public class MediatorSynchronizationContextTests
{
  // Testa se, no modo Sequential, o segundo handler começa no contexto de quem publicou, mesmo quando o primeiro
  // termina numa thread do pool, como numa aplicação Blazor Server, WPF ou WinForms
  [Fact]
  public async Task PublishAsync_Sequential_ShouldStartEachHandlerOnTheCallerContext()
  {
    // Arrange
    var recorder = new ContextRecorder();
    var services = new ServiceCollection();
    services.Configure<MediatorOptions>(options => options.NotifyPublishStrategy = ENotifyStrategy.Sequential);
    services.AddTransient<IMediator, global::Tooark.Mediator.Mediator>();
    services.AddSingleton(recorder);
    services.AddTransient<INotifyHandler<ContextProbe>, FirstContextHandler>();
    services.AddTransient<INotifyHandler<ContextProbe>, SecondContextHandler>();
    using var provider = services.BuildServiceProvider();
    var mediator = provider.GetRequiredService<IMediator>();
    using var context = new SingleThreadSynchronizationContext();

    // Act
    await context.RunAsync(() => mediator.PublishAsync(new ContextProbe(), TestContext.Current.CancellationToken));

    // Assert
    Assert.Equal(["first", "second"], recorder.Seen.Select(seen => seen.Point));
    Assert.All(recorder.Seen, seen => Assert.Same(context, seen.Context));
  }

  public sealed record ContextProbe : INotify;

  // Primeiro handler: termina numa thread do pool, como um handler que usa ConfigureAwait(false) no próprio código
  public sealed class FirstContextHandler(ContextRecorder recorder) : INotifyHandler<ContextProbe>
  {
    public async Task HandleAsync(ContextProbe notify, CancellationToken cancellationToken = default)
    {
      recorder.Record("first");

      await Task.Delay(10, cancellationToken).ConfigureAwait(false);
    }
  }

  // Segundo handler: o que mexeria na tela
  public sealed class SecondContextHandler(ContextRecorder recorder) : INotifyHandler<ContextProbe>
  {
    public Task HandleAsync(ContextProbe notify, CancellationToken cancellationToken = default)
    {
      recorder.Record("second");

      return Task.CompletedTask;
    }
  }
}
