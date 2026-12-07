namespace Tooark.Storage.Aws.Internal;

/// <summary>
/// Stream que repassa a leitura a outro e ignora o fechamento.
/// </summary>
/// <remarks>
/// O multipart do AWS SDK para um stream sem busca fecha o stream ao fim do envio, mesmo com
/// <c>AutoCloseStream</c> desligado. O contrato do <c>UploadAsync</c> diz que o stream de quem chamou não é
/// fechado, e este invólucro garante isso.
/// </remarks>
/// <param name="inner">O stream de quem chamou.</param>
internal sealed class NonClosingStream(Stream inner) : Stream
{
  #region Properties

  /// <inheritdoc/>
  public override bool CanRead => inner.CanRead;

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

  #endregion

  #region Methods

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

  #endregion
}
