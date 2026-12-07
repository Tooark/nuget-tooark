using System.Collections.Concurrent;

namespace Tooark.Tests.Mediator;

/// <summary>
/// Contexto de sincronização de uma thread só, como o de uma aplicação WPF, WinForms ou Blazor Server: o que é postado
/// nele roda na thread própria, uma coisa de cada vez.
/// </summary>
/// <remarks>
/// Serve para conferir em que contexto o código da aplicação roda. Um <c>await</c> que mantém o contexto devolve a
/// continuação a ele; um <c>ConfigureAwait(false)</c> sobre uma tarefa concluída noutra thread segue nela, com o
/// <see cref="SynchronizationContext.Current"/> nulo.
/// </remarks>
public sealed class SingleThreadSynchronizationContext : SynchronizationContext, IDisposable
{
  private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = [];
  private readonly Thread _thread;

  public SingleThreadSynchronizationContext()
  {
    _thread = new Thread(Pump) { IsBackground = true, Name = "teste-contexto" };
    _thread.Start();
  }

  public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

  public override void Send(SendOrPostCallback d, object? state) => throw new NotSupportedException();

  public override SynchronizationContext CreateCopy() => this;

  // Roda a função no contexto e devolve a tarefa que acompanha o fim dela, com a exceção quando houver
  public Task RunAsync(Func<Task> function)
  {
    var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    Post(async _ =>
    {
      try
      {
        await function();
        completion.SetResult();
      }
      catch (Exception exception)
      {
        completion.SetException(exception);
      }
    }, null);

    return completion.Task;
  }

  public void Dispose()
  {
    _queue.CompleteAdding();
    _thread.Join(TimeSpan.FromSeconds(5));
    _queue.Dispose();
  }

  private void Pump()
  {
    SetSynchronizationContext(this);

    foreach (var (callback, state) in _queue.GetConsumingEnumerable())
    {
      callback(state);
    }
  }
}

/// <summary>
/// Guarda o contexto de sincronização visto em cada ponto do código da aplicação.
/// </summary>
public sealed class ContextRecorder
{
  private readonly ConcurrentQueue<(string Point, SynchronizationContext? Context)> _seen = new();

  public IReadOnlyList<(string Point, SynchronizationContext? Context)> Seen => [.. _seen];

  public void Record(string point) => _seen.Enqueue((point, SynchronizationContext.Current));
}
