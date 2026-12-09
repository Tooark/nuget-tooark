namespace Tooark.Media.Video.Internal;

/// <summary>
/// O binário não pôde ser executado: não existe, não tem permissão de execução ou não é um executável.
/// </summary>
/// <param name="message">Descrição.</param>
/// <param name="inner">A falha original do sistema operacional.</param>
internal sealed class FFmpegStartException(string message, Exception inner) : Exception(message, inner);
