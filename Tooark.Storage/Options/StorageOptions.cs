using Tooark.Exceptions;

namespace Tooark.Storage.Options;

/// <summary>
/// Classe que representa as opções comuns aos provedores de storage.
/// </summary>
/// <remarks>
/// <para>
/// Cada provedor estende estas opções com as próprias (região, credenciais) e as lê da mesma seção
/// <c>Storage</c>: a aplicação usa um provedor por vez. As opções são validadas no registro do provedor, e um valor
/// fora do intervalo impede a aplicação de subir.
/// </para>
/// <para>
/// Com a configuração estrita do Tooark ligada (<c>"Tooark": { "StrictConfiguration": true }</c>; desligada por
/// padrão), uma chave da seção que o provedor em uso não conhece, como <c>CredentialsJson</c> com o provedor da AWS,
/// também impede a aplicação de subir.
/// </para>
/// </remarks>
public class StorageOptions
{
  #region Section

  /// <summary>
  /// Seção de configuração do storage.
  /// </summary>
  public const string Section = "Storage";

  #endregion

  #region Constants

  /// <summary>
  /// Validade máxima de uma URL assinada, em minutos: 7 dias, o limite da assinatura V4 na AWS e no Google Cloud.
  /// </summary>
  public const int MaxSignedUrlExpirationMinutes = 7 * 24 * 60;

  #endregion

  #region Properties

  /// <summary>
  /// Bucket usado pelas operações que não informam um. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// Cada operação do <c>IStorageService</c> aceita um bucket próprio, que vale no lugar deste. Sem bucket aqui nem na
  /// chamada, a operação lança <c>Storage.BucketNotConfigured</c>; a falta do bucket não impede a aplicação de subir,
  /// e a existência dele só é conferida nas operações. Espaços nas pontas são removidos.
  /// </remarks>
  public string? Bucket { get; set; }

  /// <summary>
  /// Validade, em minutos, das URLs assinadas pedidas sem validade. Padrão: 5.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Vale para o <c>GetSignedUrlAsync</c> chamado sem <c>expiration</c>; a validade informada na chamada vale no lugar
  /// desta. Depois do prazo, o storage recusa a URL e quem a recebeu precisa de uma nova. Um prazo maior dá mais tempo
  /// para um download ou upload lento, e deixa a URL utilizável por mais tempo se ela vazar.
  /// </para>
  /// <para>
  /// Aceita de 1 a 10080 (7 dias); fora disso, a aplicação não sobe, com
  /// <c>Options.Storage.SignedUrlExpirationInvalid;10080</c>. A credencial usada na assinatura pode encerrar a URL
  /// antes do prazo: veja o README do provedor.
  /// </para>
  /// </remarks>
  public int SignedUrlExpirationMinutes { get; set; } = 5;

  #endregion

  #region Validate

  /// <summary>
  /// Valida as opções.
  /// </summary>
  /// <exception cref="InternalServerErrorException">Quando a validade da URL assinada está fora do intervalo aceito.</exception>
  public virtual void Validate()
  {
    if (SignedUrlExpirationMinutes is < 1 or > MaxSignedUrlExpirationMinutes)
    {
      throw new InternalServerErrorException($"Options.Storage.SignedUrlExpirationInvalid;{MaxSignedUrlExpirationMinutes}");
    }
  }

  #endregion
}
