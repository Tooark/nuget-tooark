using System.Text.Json.Serialization;

namespace Tooark.Storage.Enums;

/// <summary>
/// Enumeração para definir como o navegador envia o arquivo de uma sessão de upload direto.
/// </summary>
/// <remarks>
/// O backend é o mesmo nos dois provedores; o front-end lê o modo da sessão e segue o fluxo correspondente. Com o
/// <c>System.Text.Json</c>, o modo sai pelo nome (<c>"Parts"</c> ou <c>"Resumable"</c>), com ou sem política de nomes,
/// para o front-end não depender de números. Um conversor de enum registrado nas opções do serializador vale no lugar
/// deste, e outro serializador segue a própria regra.
/// </remarks>
[JsonConverter(typeof(JsonStringEnumConverter<EDirectUploadMode>))]
public enum EDirectUploadMode
{
  /// <summary>
  /// Partes independentes, cada uma com a própria URL assinada (multipart da AWS e dos serviços compatíveis).
  /// </summary>
  /// <remarks>
  /// O navegador envia cada parte com <c>PUT</c> na URL dela, em qualquer ordem e em paralelo, guarda o cabeçalho
  /// <c>ETag</c> de cada resposta e devolve ao backend os números e os ETags, que concluem o upload.
  /// </remarks>
  Parts = 0,

  /// <summary>
  /// Uma única sessão resumível, que recebe os blocos em sequência (upload resumível do Google Cloud Storage).
  /// </summary>
  /// <remarks>
  /// O navegador envia os blocos com <c>PUT</c> na URI da sessão, um após o outro, com o cabeçalho
  /// <c>Content-Range</c>. O último bloco já cria o objeto; o backend só confere o resultado na conclusão.
  /// </remarks>
  Resumable = 1
}
