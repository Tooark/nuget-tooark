using Microsoft.Extensions.Options;
using Tooark.Caching.Distributed.Injections;
using Tooark.Caching.Distributed.Options;
using Tooark.Exceptions;

namespace Tooark.Caching.Distributed.Internal;

/// <summary>
/// Validação das opções do nível distribuído com os valores finais, no início da aplicação.
/// </summary>
/// <remarks>
/// <para>
/// Roda sobre as opções que a conexão e o motor recebem: a seção, a <c>Action</c> do registro e qualquer
/// <c>services.Configure&lt;DistributedCacheOptions&gt;</c> ou <c>PostConfigure</c> da aplicação, que pode informar a
/// <see cref="DistributedCacheOptions.ConnectionString"/> lida de um cofre. Com o <c>ValidateOnStart</c>, o host não
/// sobe com uma opção ausente ou inválida; sem host, a falha chega no primeiro uso do cache.
/// </para>
/// <para>
/// Roda uma vez por container: o valor conferido fica congelado (<c>OptionsOnStart.Freeze</c>), e a recarga da
/// configuração não chega à conexão nem ao motor, nem monta as opções de novo.
/// </para>
/// </remarks>
/// <param name="backplane">Se o backplane foi registrado.</param>
/// <param name="distributedLock">Se a trava distribuída foi registrada.</param>
internal sealed class DistributedCacheOptionsValidator(bool backplane, bool distributedLock) : IValidateOptions<DistributedCacheOptions>
{
  /// <summary>
  /// Confere as opções e o backplane e a trava decididos no registro.
  /// </summary>
  /// <param name="name">Nome das opções.</param>
  /// <param name="options">Opções do nível distribuído já configuradas.</param>
  /// <returns>Sucesso quando as opções são válidas; as opções nomeadas, que o pacote não usa, ficam de fora.</returns>
  /// <exception cref="InternalServerErrorException">
  /// Quando alguma opção é inválida, ou quando o backplane ou a trava mudaram fora do registro
  /// (<c>Options.Cache.Distributed.RegistrationOnly;{opção}</c>).
  /// </exception>
  public ValidateOptionsResult Validate(string? name, DistributedCacheOptions options)
  {
    if (name != Microsoft.Extensions.Options.Options.DefaultName)
    {
      return ValidateOptionsResult.Skip;
    }

    // Lança a exceção das demais validações do pacote, com a mensagem em chave, em vez de devolver falha
    TooarkDependencyInjection.Check(options, backplane, distributedLock);

    return ValidateOptionsResult.Success;
  }
}
