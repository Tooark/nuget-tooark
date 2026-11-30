using Tooark.Exceptions;

namespace Tooark.Securities.Interfaces;

/// <summary>
/// Interface para o serviço de criptografia.
/// </summary>
public interface ICryptographyService
{
  /// <summary>
  /// Criptografa um texto usando o algoritmo configurado.
  /// </summary>
  /// <remarks>
  /// Suporta os algoritmos:
  /// - AES-256-CBC (Opção "CBC")
  /// - AES-256-GCM (Opção "GCM", padrão)
  /// O "CBCUnsafe" só decifra. Com chaves identificadas, cifra com a chave corrente, no formato
  /// <c>tk1.&lt;id&gt;.&lt;payload&gt;</c>.
  /// </remarks>
  /// <param name="plainText">Texto plano para criptografar.</param>
  /// <returns>Texto criptografado em Base64.</returns>
  /// <exception cref="BadRequestException">Quando o texto plano não é fornecido.</exception>
  /// <exception cref="InternalServerErrorException">Quando o algoritmo configurado é apenas para descriptografia (CBCUnsafe).</exception>
  string Encrypt(string plainText);

  /// <summary>
  /// Descriptografa um texto usando o algoritmo configurado.
  /// </summary>
  /// <remarks>
  /// Suporta os algoritmos:
  /// - AES-256-CBC (Opção "CBC")
  /// - AES-256-GCM (Opção "GCM", padrão)
  /// - AES-256-CBC com IV zerado (Opção "CBCUnsafe", só para dados legados)
  /// Com chaves identificadas, abre cada valor com a chave do próprio prefixo, e o valor sem prefixo com a chave
  /// legada.
  /// </remarks>
  /// <param name="cipherText">Texto criptografado em Base64.</param>
  /// <returns>Texto plano descriptografado.</returns>
  /// <exception cref="BadRequestException">Quando o texto criptografado não é fornecido.</exception>
  /// <exception cref="BadRequestException">Quando o texto criptografado é inválido.</exception>
  /// <exception cref="BadRequestException">Com chaves identificadas, quando a chave do valor não está configurada (<c>Cryptography.KeyNotFound</c>) ou o valor não tem prefixo e não há chave legada (<c>Cryptography.LegacyKeyNotConfigured</c>).</exception>
  string Decrypt(string cipherText);
}
