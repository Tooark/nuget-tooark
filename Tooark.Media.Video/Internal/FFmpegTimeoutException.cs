namespace Tooark.Media.Video.Internal;

/// <summary>
/// O processo passou do tempo máximo e foi encerrado.
/// </summary>
/// <param name="message">Descrição, com o binário e o tempo.</param>
internal sealed class FFmpegTimeoutException(string message) : Exception(message);
