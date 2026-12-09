using System.IO.Pipelines;
using System.Runtime.ExceptionServices;
using Tooark.Exceptions;

namespace Tooark.Storage.Gcp.Internal;

/// <summary>
/// Transforma um download que escreve num stream de destino num stream de leitura, sem guardar o conteúdo.
/// </summary>
/// <remarks>
/// <para>
/// O cliente do Google escreve o objeto num stream de destino. O download corre em segundo plano escrevendo num
/// <see cref="Pipe"/>, e quem chamou lê do outro lado, com contrapressão: o download só avança quando a leitura
/// consome, e a memória fica limitada a um bloco do cliente e ao buffer do pipe.
/// </para>
/// <para>
/// O stream só é devolvido depois do primeiro bloco ou do fim do download, para que um objeto inexistente ou um
/// acesso negado continuem saindo de quem abriu o download. Uma falha depois disso aparece na leitura, como
/// <see cref="InternalServerErrorException"/> com <c>Storage.DownloadFailed</c>. Fechar o stream antes do fim cancela
/// o download.
/// </para>
/// </remarks>
internal static class StreamingDownload
{
  #region Constants

  /// <summary>
  /// Quantos bytes o pipe acumula antes de pausar o download.
  /// </summary>
  private const long PauseWriterThreshold = 1024 * 1024;

  /// <summary>
  /// Quantos bytes o pipe precisa ter, no máximo, para o download voltar a escrever.
  /// </summary>
  private const long ResumeWriterThreshold = 512 * 1024;

  #endregion

  #region Methods

  /// <summary>
  /// Inicia o download e devolve o stream de leitura.
  /// </summary>
  /// <param name="download">O download, que escreve no stream recebido e respeita o token.</param>
  /// <param name="cancellationToken">Token de cancelamento, que vale até o stream ser devolvido.</param>
  /// <returns>O stream de leitura; quem chama o fecha.</returns>
  internal static async Task<Stream> OpenAsync(Func<Stream, CancellationToken, Task> download, CancellationToken cancellationToken)
  {
    var pipe = new Pipe(new PipeOptions(
      pauseWriterThreshold: PauseWriterThreshold,
      resumeWriterThreshold: ResumeWriterThreshold,
      useSynchronizationContext: false));
    var cancellation = new CancellationTokenSource();
    var destination = new PipeWriterStream(pipe.Writer);

    // O cliente pode escrever de forma síncrona: em segundo plano, a escrita nunca espera por uma leitura que não começou
    var transfer = Task.Run(() => TransferAsync(download, destination, pipe.Writer, cancellation.Token), CancellationToken.None);

    // Até o primeiro bloco, o cancelamento de quem chamou vale para o download; depois, só o fechamento do stream
    var registration = cancellationToken.Register(static state => ((CancellationTokenSource)state!).Cancel(), cancellation);

    await using (registration.ConfigureAwait(false))
    {
      await Task.WhenAny(destination.Started, transfer).ConfigureAwait(false);
    }

    if (!destination.Started.IsCompleted && await transfer.ConfigureAwait(false) is { } failure)
    {
      // Falhou antes do primeiro byte: a falha sai daqui, como num download comum
      await pipe.Reader.CompleteAsync().ConfigureAwait(false);
      cancellation.Dispose();
      ExceptionDispatchInfo.Throw(failure);
    }

    return new PipeReaderDownloadStream(pipe.Reader.AsStream(), cancellation);
  }

  /// <summary>
  /// Executa o download, fechando o lado de escrita do pipe no fim.
  /// </summary>
  /// <param name="download">O download.</param>
  /// <param name="destination">O stream de destino, sobre o pipe.</param>
  /// <param name="writer">O lado de escrita do pipe.</param>
  /// <param name="cancellationToken">Token que cancela o download.</param>
  /// <returns>A falha do download, ou nulo quando ele terminou.</returns>
  private static async Task<Exception?> TransferAsync(
    Func<Stream, CancellationToken, Task> download,
    PipeWriterStream destination,
    PipeWriter writer,
    CancellationToken cancellationToken)
  {
    try
    {
      await download(destination, cancellationToken).ConfigureAwait(false);
      await writer.CompleteAsync().ConfigureAwait(false);

      return null;
    }
    catch (Exception e)
    {
      // Depois do primeiro byte, quem lê já recebeu o stream: a falha aparece na leitura, já traduzida
      await writer.CompleteAsync(destination.Started.IsCompleted ? new InternalServerErrorException("Storage.DownloadFailed", e) : e).ConfigureAwait(false);

      return e;
    }
  }

  #endregion

  #region Nested Types

  /// <summary>
  /// Stream de escrita sobre o pipe, que avisa quando recebe o primeiro bloco.
  /// </summary>
  /// <param name="writer">O lado de escrita do pipe.</param>
  private sealed class PipeWriterStream(PipeWriter writer) : Stream
  {
    /// <summary>
    /// Conclui no primeiro bloco escrito.
    /// </summary>
    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Tarefa concluída quando o primeiro bloco chega.
    /// </summary>
    public Task Started => _started.Task;

    /// <inheritdoc/>
    public override bool CanRead => false;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => true;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
      get => throw new NotSupportedException();
      set => throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
      // O aviso vem antes da escrita: a escrita pode esperar a leitura, que só começa depois do aviso
      _started.TrySetResult();

      var result = await writer.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);

      // Quem lia fechou o stream: não há para quem continuar baixando
      if (result.IsCompleted)
      {
        throw new OperationCanceledException(cancellationToken);
      }
    }

    /// <inheritdoc/>
    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
      WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) =>
      WriteAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

    /// <inheritdoc/>
    public override void Write(ReadOnlySpan<byte> buffer) => Write(buffer.ToArray(), 0, buffer.Length);

    /// <inheritdoc/>
    public override void Flush()
    {
      // Cada escrita já entrega o bloco ao pipe
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();
  }

  /// <summary>
  /// Stream de leitura do download, que cancela o download ao ser fechado.
  /// </summary>
  /// <param name="inner">O lado de leitura do pipe, como stream.</param>
  /// <param name="cancellation">A origem do token do download.</param>
  private sealed class PipeReaderDownloadStream(Stream inner, CancellationTokenSource cancellation) : Stream
  {
    /// <summary>
    /// Indica se o stream já foi fechado.
    /// </summary>
    private int _closed;

    /// <inheritdoc/>
    public override bool CanRead => _closed == 0;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
      get => throw new NotSupportedException();
      set => throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

    /// <inheritdoc/>
    public override int Read(Span<byte> buffer) => inner.Read(buffer);

    /// <inheritdoc/>
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
      inner.ReadAsync(buffer, offset, count, cancellationToken);

    /// <inheritdoc/>
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
      inner.ReadAsync(buffer, cancellationToken);

    /// <inheritdoc/>
    public override void Flush()
    {
      // Só leitura: não há o que descarregar
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
      if (disposing && Interlocked.Exchange(ref _closed, 1) == 0)
      {
        // Cancela antes de fechar a leitura: o download para de buscar bytes que ninguém vai ler
        cancellation.Cancel();
        cancellation.Dispose();
        inner.Dispose();
      }

      base.Dispose(disposing);
    }

    /// <inheritdoc/>
    public override async ValueTask DisposeAsync()
    {
      if (Interlocked.Exchange(ref _closed, 1) == 0)
      {
        await cancellation.CancelAsync().ConfigureAwait(false);
        cancellation.Dispose();
        await inner.DisposeAsync().ConfigureAwait(false);
      }

      await base.DisposeAsync().ConfigureAwait(false);
    }
  }

  #endregion
}
