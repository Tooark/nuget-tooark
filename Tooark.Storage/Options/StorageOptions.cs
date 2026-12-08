using Tooark.Exceptions;
using Tooark.Storage.Internal;

namespace Tooark.Storage.Options;

/// <summary>
/// Classe que representa as opções comuns aos provedores de storage.
/// </summary>
/// <remarks>
/// <para>
/// Cada provedor estende estas opções com as próprias (região, credenciais) e as lê da mesma seção
/// <c>Storage</c>: a aplicação usa um provedor por vez. As opções são conferidas no início da aplicação, com as
/// opções finais, e um valor fora do intervalo impede a aplicação de subir.
/// </para>
/// <para>
/// Com a configuração estrita do Tooark, ligada por padrão, uma chave da seção que o provedor em uso não conhece,
/// como <c>CredentialsJson</c> com o provedor da AWS, também impede a aplicação de subir.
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

  /// <summary>
  /// Menor tamanho aceito para a parte de um upload, em MiB: 5, o mínimo da AWS para as partes de um multipart.
  /// </summary>
  public const int MinUploadPartSizeMegabytes = 5;

  /// <summary>
  /// Maior tamanho aceito para a parte de um upload, em MiB: 1024 (1 GiB).
  /// </summary>
  /// <remarks>
  /// No upload pelo servidor, uma parte inteira fica em memória enquanto é enviada; o limite impede que uma
  /// configuração errada reserve gigabytes por upload.
  /// </remarks>
  public const int MaxUploadPartSizeMegabytes = 1024;

  /// <summary>
  /// Maior valor aceito para o limite de upload, em MiB: 5 TiB, o maior objeto aceito pelo Google Cloud Storage e o
  /// teto comum aos provedores.
  /// </summary>
  public const int MaxUploadSizeLimitMegabytes = 5 * 1024 * 1024;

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
  /// Validade, em minutos, das URLs e dos formulários assinados pedidos sem validade. Padrão: 5.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Vale para o <c>GetSignedUrlAsync</c> chamado sem <c>expiration</c> e para o <c>CreateUploadFormAsync</c> chamado
  /// sem <c>Expiration</c>; a validade informada na chamada vale no lugar desta. Depois do prazo, o storage recusa a
  /// URL e quem a recebeu precisa de uma nova. Um prazo maior dá mais tempo para um download ou upload lento, e deixa
  /// a URL utilizável por mais tempo se ela vazar.
  /// </para>
  /// <para>
  /// Aceita de 1 a 10080 (7 dias); fora disso, a aplicação não sobe, com
  /// <c>Options.Storage.SignedUrlExpirationInvalid;10080</c>. A credencial usada na assinatura pode encerrar a URL
  /// antes do prazo: veja o README do provedor.
  /// </para>
  /// </remarks>
  public int SignedUrlExpirationMinutes { get; set; } = 5;

  /// <summary>
  /// Tamanho, em MiB, de cada parte de um upload grande. Padrão: 16.
  /// </summary>
  /// <remarks>
  /// <para>
  /// No <c>UploadAsync</c>, um conteúdo maior que este valor sai em partes: o multipart do S3 e o upload resumível
  /// em blocos do Google Cloud Storage. Um conteúdo menor sai inteiro, num <c>PutObject</c> no S3 e num bloco no
  /// Google Cloud; no S3, um stream que não permite busca sempre sai em multipart. Cada parte inteira fica em memória
  /// enquanto é enviada quando o stream não permite busca (no S3) e sempre no Google Cloud: um valor maior faz menos
  /// requisições e usa mais memória por upload em andamento.
  /// </para>
  /// <para>
  /// No upload direto do navegador (<c>IDirectUploadService</c>), é o tamanho das partes na AWS e dos blocos no
  /// Google Cloud. Na AWS, sobe sozinho quando o arquivo passaria de 10.000 partes, o limite do S3. Num upload pelo
  /// servidor de um stream sem tamanho conhecido no S3, nada sobe sozinho: o maior objeto possível é este valor vezes
  /// 10.000 (156 GiB com o padrão).
  /// </para>
  /// <para>
  /// Aceita de 5 (o mínimo do S3) a 1024; fora disso, a aplicação não sobe, com
  /// <c>Options.Storage.UploadPartSizeInvalid;5;1024</c>. Por ser um número inteiro de MiB, é sempre múltiplo de
  /// 256 KiB, como o Google Cloud exige dos blocos.
  /// </para>
  /// </remarks>
  public int UploadPartSizeMegabytes { get; set; } = 16;

  /// <summary>
  /// Maior arquivo, em MiB, que o navegador pode enviar pelo upload direto ou pelo formulário assinado. Padrão: 5120
  /// (5 GiB).
  /// </summary>
  /// <remarks>
  /// <para>
  /// Vale para o <c>IDirectUploadService</c>: uma sessão pedida para um arquivo maior, ou um formulário com tamanho
  /// máximo acima deste, é recusada com <c>Storage.UploadSizeInvalid;{limite}</c>. É o teto da aplicação; cada
  /// chamada declara o tamanho do arquivo (sessão) ou um máximo menor (formulário). Não vale para o
  /// <c>UploadAsync</c>, em que o conteúdo vem do próprio servidor.
  /// </para>
  /// <para>
  /// Aceita de 1 a 5242880 (5 TiB); fora disso, a aplicação não sobe, com
  /// <c>Options.Storage.MaxUploadSizeInvalid;5242880</c>.
  /// </para>
  /// </remarks>
  public int MaxUploadSizeMegabytes { get; set; } = 5120;

  /// <summary>
  /// Validade, em minutos, das URLs de uma sessão de upload direto pedida sem validade. Padrão: 60.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Na AWS, é a validade das URLs de cada parte: o navegador precisa enviar todas as partes antes do prazo, ou a
  /// aplicação aborta o upload e abre outro. Um prazo maior dá tempo a um arquivo grande numa conexão lenta, e
  /// deixa as URLs utilizáveis por mais tempo se vazarem.
  /// </para>
  /// <para>
  /// No Google Cloud, não se aplica: a sessão resumível vale uma semana, prazo fixado pelo Google, e a aplicação a
  /// encerra antes com <c>AbortUploadAsync</c>. Aceita de 1 a 10080 (7 dias); fora disso, a aplicação não sobe, com
  /// <c>Options.Storage.UploadSessionExpirationInvalid;10080</c>.
  /// </para>
  /// </remarks>
  public int UploadSessionExpirationMinutes { get; set; } = 60;

  /// <summary>
  /// Valor do cabeçalho <c>Cache-Control</c> gravado nos objetos enviados sem um próprio, como
  /// <c>private, max-age=31536000, immutable</c>. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Vale para o <c>UploadAsync</c> e para o upload direto e o formulário assinado chamados sem
  /// <c>CacheControl</c>. O storage devolve o valor em cada download, e navegadores e CDNs decidem por ele quanto
  /// tempo guardar o arquivo: um prazo longo tira carga do storage, e uma cópia antiga continua sendo servida depois
  /// que o objeto muda na mesma chave.
  /// </para>
  /// <para>
  /// Sem valor, o objeto fica sem <c>Cache-Control</c>, e o cache segue a regra de quem o serve: veja o README do
  /// provedor. Um valor que não é um <c>Cache-Control</c> válido impede a aplicação de subir, com
  /// <c>Options.Storage.CacheControlInvalid</c>. Espaços nas pontas são removidos.
  /// </para>
  /// </remarks>
  public string? CacheControl { get; set; }

  #endregion

  #region Validate

  /// <summary>
  /// Valida as opções.
  /// </summary>
  /// <exception cref="InternalServerErrorException">
  /// Quando a validade da URL assinada, o tamanho da parte, o limite de upload ou a validade da sessão de upload estão
  /// fora do intervalo aceito, ou quando o <c>Cache-Control</c> padrão é inválido.
  /// </exception>
  public virtual void Validate()
  {
    if (SignedUrlExpirationMinutes is < 1 or > MaxSignedUrlExpirationMinutes)
    {
      throw new InternalServerErrorException($"Options.Storage.SignedUrlExpirationInvalid;{MaxSignedUrlExpirationMinutes}");
    }

    if (UploadPartSizeMegabytes is < MinUploadPartSizeMegabytes or > MaxUploadPartSizeMegabytes)
    {
      throw new InternalServerErrorException(
        $"Options.Storage.UploadPartSizeInvalid;{MinUploadPartSizeMegabytes};{MaxUploadPartSizeMegabytes}");
    }

    if (MaxUploadSizeMegabytes is < 1 or > MaxUploadSizeLimitMegabytes)
    {
      throw new InternalServerErrorException($"Options.Storage.MaxUploadSizeInvalid;{MaxUploadSizeLimitMegabytes}");
    }

    if (UploadSessionExpirationMinutes is < 1 or > MaxSignedUrlExpirationMinutes)
    {
      throw new InternalServerErrorException($"Options.Storage.UploadSessionExpirationInvalid;{MaxSignedUrlExpirationMinutes}");
    }

    // Um valor inválido só apareceria no primeiro upload, recusado pelo provedor ou gravado quebrado no objeto
    if (!string.IsNullOrWhiteSpace(CacheControl) && !StorageGuard.IsValidCacheControl(CacheControl))
    {
      throw new InternalServerErrorException("Options.Storage.CacheControlInvalid");
    }
  }

  #endregion
}
