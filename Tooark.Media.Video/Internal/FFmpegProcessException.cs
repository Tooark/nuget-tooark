namespace Tooark.Media.Video.Internal;

/// <summary>
/// Falha de um processo do FFmpeg: o código de saída e o fim da saída de erro.
/// </summary>
/// <remarks>
/// Fica só como exceção interna de uma exceção do Tooark, para diagnóstico: a saída de erro pode citar caminhos do
/// servidor e detalhes do arquivo, e nunca vai para a mensagem que chega a quem chamou a API.
/// </remarks>
/// <param name="message">Descrição da falha, com o código de saída e o fim da saída de erro.</param>
internal sealed class FFmpegProcessException(string message) : Exception(message);
