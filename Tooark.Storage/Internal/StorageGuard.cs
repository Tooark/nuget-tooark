using System.Net.Http.Headers;
using System.Text;
using Tooark.Exceptions;
using Tooark.Storage.Options;

namespace Tooark.Storage.Internal;

/// <summary>
/// Validações comuns às bases dos serviços de storage.
/// </summary>
/// <remarks>
/// A base do <c>IStorageService</c> e a do <c>IDirectUploadService</c> conferem a chave, o bucket e a validade com as
/// mesmas regras e as mesmas mensagens.
/// </remarks>
internal static class StorageGuard
{
  #region Constants

  /// <summary>
  /// Bytes em um MiB.
  /// </summary>
  internal const long BytesPerMegabyte = 1024 * 1024;

  #endregion

  #region Methods

  /// <summary>
  /// Resolve o bucket da operação.
  /// </summary>
  /// <param name="bucket">O bucket informado na chamada.</param>
  /// <param name="options">As opções do storage.</param>
  /// <returns>O bucket informado, ou o das opções, sem espaços nas pontas.</returns>
  /// <exception cref="InternalServerErrorException">Quando nenhum bucket foi informado nem configurado.</exception>
  internal static string ResolveBucket(string? bucket, StorageOptions options)
  {
    var resolved = string.IsNullOrWhiteSpace(bucket) ? options.Bucket : bucket;

    return string.IsNullOrWhiteSpace(resolved)
      ? throw new InternalServerErrorException("Storage.BucketNotConfigured")
      : resolved.Trim();
  }

  /// <summary>
  /// Valida a chave do objeto.
  /// </summary>
  /// <param name="key">A chave informada.</param>
  /// <returns>A mesma chave.</returns>
  /// <exception cref="BadRequestException">Quando a chave está em branco ou passa do tamanho máximo.</exception>
  internal static string ValidateKey(string key)
  {
    if (string.IsNullOrWhiteSpace(key))
    {
      throw new BadRequestException("Storage.KeyRequired");
    }

    if (Encoding.UTF8.GetByteCount(key) > StorageServiceBase.MaxKeyBytes)
    {
      throw new BadRequestException($"Storage.KeyTooLong;{StorageServiceBase.MaxKeyBytes}");
    }

    return key;
  }

  /// <summary>
  /// Resolve a validade de uma URL ou sessão assinada.
  /// </summary>
  /// <param name="expiration">A validade informada na chamada.</param>
  /// <param name="defaultMinutes">A validade das opções, em minutos, usada sem validade na chamada.</param>
  /// <returns>A validade informada, ou a das opções.</returns>
  /// <exception cref="BadRequestException">Quando a validade não é positiva ou passa de 7 dias.</exception>
  internal static TimeSpan ResolveExpiration(TimeSpan? expiration, int defaultMinutes)
  {
    var resolved = expiration ?? TimeSpan.FromMinutes(defaultMinutes);

    if (resolved <= TimeSpan.Zero || resolved > TimeSpan.FromMinutes(StorageOptions.MaxSignedUrlExpirationMinutes))
    {
      throw new BadRequestException($"Storage.SignedUrlExpirationInvalid;{StorageOptions.MaxSignedUrlExpirationMinutes}");
    }

    return resolved;
  }

  /// <summary>
  /// Lê o <c>Cache-Control</c> padrão das opções.
  /// </summary>
  /// <param name="options">As opções do storage.</param>
  /// <returns>O valor das opções sem espaços nas pontas, ou nulo quando não configurado.</returns>
  internal static string? DefaultCacheControl(StorageOptions options) =>
    string.IsNullOrWhiteSpace(options.CacheControl) ? null : options.CacheControl.Trim();

  /// <summary>
  /// Indica se o texto é um valor válido para o cabeçalho <c>Cache-Control</c>.
  /// </summary>
  /// <remarks>
  /// Além do formato, recusa quebras de linha e caracteres fora do ASCII visível, que um cabeçalho HTTP não carrega.
  /// </remarks>
  /// <param name="value">O valor.</param>
  /// <returns>Verdadeiro quando o valor é aceito.</returns>
  internal static bool IsValidCacheControl(string value)
  {
    var trimmed = value.Trim();

    return trimmed.Length > 0 &&
      trimmed.All(c => c is >= ' ' and <= '~') &&
      CacheControlHeaderValue.TryParse(trimmed, out _);
  }

  /// <summary>
  /// Remove os espaços nas pontas e as aspas que o provedor devolve em volta do ETag.
  /// </summary>
  /// <remarks>
  /// A base do <c>IStorageService</c> e a do <c>IDirectUploadService</c> usam a mesma regra: o mesmo objeto sai com o
  /// mesmo ETag pelos dois serviços.
  /// </remarks>
  /// <param name="etag">O ETag do provedor.</param>
  /// <returns>O ETag sem espaços nas pontas e sem aspas, ou nulo quando vazio.</returns>
  internal static string? NormalizeETag(string? etag) => string.IsNullOrEmpty(etag) ? null : etag.Trim().Trim('"');

  #endregion
}
