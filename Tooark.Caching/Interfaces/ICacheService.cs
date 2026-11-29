using Tooark.Caching.Enums;
using Tooark.Exceptions;

namespace Tooark.Caching.Interfaces;

/// <summary>
/// Cache da aplicação: memória da instância e, com o <c>Tooark.Caching.Distributed</c>, um servidor compartilhado.
/// </summary>
/// <remarks>
/// <para>
/// Registrado com escopo pelo <c>AddTooarkCache</c>, porque lê o tenant da requisição: num singleton ou num serviço em
/// segundo plano, crie um escopo, como para o <c>DbContext</c>. O tenant é lido a cada chamada, então um escopo que
/// informa o tenant depois de resolver o serviço já grava no tenant certo.
/// </para>
/// <para>
/// <b>Isolamento por tenant.</b> Com um <c>ITenantProvider</c> registrado e <c>Cache:TenantScope</c> ligado (o
/// padrão), toda entrada no escopo <see cref="ECacheScope.Tenant"/> ganha o tenant corrente na chave: dois tenants com a
/// mesma chave têm entradas separadas, e as tags também são do tenant. Sem tenant corrente (requisição anônima, job
/// que não informou o tenant), a entrada do tenant não é lida nem gravada: o factory roda a cada chamada, nada é
/// guardado, e a remoção falha com <c>Cache.Tenant.NotResolved</c>. Os dados de um tenant nunca chegam a outro, nem a
/// quem está sem tenant. O que não pertence a nenhum tenant vai no escopo <see cref="ECacheScope.Shared"/>.
/// </para>
/// <para>
/// <b>Valores.</b> Na memória, o cache guarda a referência do objeto: quem lê recebe a mesma instância que os demais.
/// Guarde objetos imutáveis (records, DTOs) e nunca entidades rastreadas pelo <c>DbContext</c>. Usar a mesma chave com
/// tipos diferentes falha com <c>Cache.TypeMismatch</c>.
/// </para>
/// <para>
/// <b>Remover não garante o valor novo.</b> Uma leitura que começou antes de uma gravação na origem pode guardar o valor
/// antigo depois da remoção da chave. O tempo da entrada limita quanto tempo esse valor fica: use tempos compatíveis
/// com o quanto o dado pode ficar desatualizado.
/// </para>
/// </remarks>
public interface ICacheService
{
  /// <summary>
  /// Devolve o valor guardado ou, sem valor, roda o factory, guarda o resultado e o devolve.
  /// </summary>
  /// <remarks>
  /// <para>
  /// <b>Stampede.</b> Chamadas simultâneas pela mesma chave rodam o factory uma vez só nesta instância (e entre as
  /// instâncias, com a trava distribuída do <c>Tooark.Caching.Distributed</c>); as demais esperam e recebem o mesmo
  /// valor.
  /// </para>
  /// <para>
  /// <b>Falhas do factory.</b> A exceção do factory chega a quem chamou como foi lançada, e nada é guardado. Com o
  /// fail-safe ligado (<c>Cache:FailSafe:Enabled</c>, o padrão) e um valor vencido ainda guardado, uma falha da origem
  /// devolve o valor vencido no lugar da exceção, e ele vale por mais <c>Cache:FailSafe:ThrottleSeconds</c> antes de a
  /// origem ser consultada de novo. Uma <see cref="TooarkException"/> 4xx (menos 408 e 429), como a
  /// <see cref="NotFoundException"/>, é uma resposta da origem, e não uma falha: chega a quem chamou mesmo com um valor
  /// vencido, e o valor vencido é removido.
  /// </para>
  /// <para>
  /// <b>Sem cache negativo.</b> Este get-or-set não guarda "não existe". Para isso, use a sobrecarga cujo factory
  /// devolve <see cref="CacheResult{T}"/>; a chave que guarda uma ausência falha aqui com <c>Cache.TypeMismatch</c>.
  /// </para>
  /// </remarks>
  /// <typeparam name="T">O tipo do valor.</typeparam>
  /// <param name="key">A chave da aplicação, sem o tenant, que o cache acrescenta.</param>
  /// <param name="factory">Busca o valor na origem quando não há valor guardado.</param>
  /// <param name="options">Opções da entrada. Padrão: <see cref="CacheEntryOptions.Default"/>.</param>
  /// <param name="cancellationToken">O token de cancelamento para a operação assíncrona. Opcional.</param>
  /// <returns>O valor guardado ou o devolvido pelo factory.</returns>
  /// <exception cref="ArgumentNullException">Quando o factory é nulo.</exception>
  /// <exception cref="InternalServerErrorException">Quando a chave, as opções ou o uso são inválidos (<c>Cache.*</c>).</exception>
  ValueTask<T> GetOrSetAsync<T>(
    string key,
    Func<CancellationToken, Task<T>> factory,
    CacheEntryOptions? options = null,
    CancellationToken cancellationToken = default
  );

  /// <summary>
  /// Devolve o resultado guardado ou, sem resultado, roda o factory, guarda o valor ou a ausência e o devolve: o cache
  /// negativo.
  /// </summary>
  /// <remarks>
  /// <para>
  /// O factory diz se o valor existe: <see cref="CacheResult{T}.Found(T)"/> é guardado pelo tempo da entrada e
  /// <see cref="CacheResult{T}.NotFound"/>, pelo tempo do cache negativo (<see cref="CacheEntryOptions.NegativeDuration"/>
  /// ou <c>Cache:NegativeDurationSeconds</c>). Um factory que devolve <see cref="CacheResult{T}.Miss"/> falha com
  /// <c>Cache.Factory.ResultInvalid</c>. Um factory que lança, como um handler que lança
  /// <see cref="NotFoundException"/>, não guarda nada: a ausência só é guardada quando o factory a devolve.
  /// </para>
  /// <para>
  /// Stampede, falhas e fail-safe seguem a outra sobrecarga; o fail-safe também devolve uma ausência vencida quando a
  /// origem falha. Com <see cref="CacheEntryOptions.UseBloomFilter"/>, a chave que o filtro nega devolve
  /// <see cref="CacheResult{T}.NotFound"/> sem rodar o factory (veja <see cref="ICacheBloomFilter"/>).
  /// </para>
  /// </remarks>
  /// <typeparam name="T">O tipo do valor.</typeparam>
  /// <param name="key">A chave da aplicação, sem o tenant, que o cache acrescenta.</param>
  /// <param name="factory">Busca o valor na origem e diz se ele existe.</param>
  /// <param name="options">Opções da entrada. Padrão: <see cref="CacheEntryOptions.Default"/>.</param>
  /// <param name="cancellationToken">O token de cancelamento para a operação assíncrona. Opcional.</param>
  /// <returns>O valor (<see cref="CacheResult{T}.HasValue"/>) ou a ausência (<see cref="CacheResult{T}.IsNotFound"/>).</returns>
  /// <exception cref="ArgumentNullException">Quando o factory é nulo.</exception>
  /// <exception cref="InternalServerErrorException">Quando a chave, as opções ou o uso são inválidos (<c>Cache.*</c>).</exception>
  ValueTask<CacheResult<T>> GetOrSetAsync<T>(
    string key,
    Func<CancellationToken, Task<CacheResult<T>>> factory,
    CacheEntryOptions? options = null,
    CancellationToken cancellationToken = default
  );

  /// <summary>
  /// Lê o cache sem consultar a origem.
  /// </summary>
  /// <remarks>
  /// Um valor vencido não é devolvido, mesmo com o fail-safe. Sem tenant corrente, a entrada do tenant devolve
  /// <see cref="CacheResult{T}.Miss"/>.
  /// </remarks>
  /// <typeparam name="T">O tipo do valor.</typeparam>
  /// <param name="key">A chave da aplicação, sem o tenant.</param>
  /// <param name="scope">O escopo da entrada. Padrão: <see cref="ECacheScope.Tenant"/>.</param>
  /// <param name="cancellationToken">O token de cancelamento para a operação assíncrona. Opcional.</param>
  /// <returns>O valor, a ausência guardada ou <see cref="CacheResult{T}.Miss"/> quando não há nada guardado.</returns>
  /// <exception cref="InternalServerErrorException">Quando a chave é inválida ou a entrada guarda outro tipo (<c>Cache.*</c>).</exception>
  ValueTask<CacheResult<T>> TryGetAsync<T>(string key, ECacheScope scope = ECacheScope.Tenant, CancellationToken cancellationToken = default);

  /// <summary>
  /// Guarda um valor, substituindo o que houver na chave.
  /// </summary>
  /// <remarks>
  /// Sem tenant corrente, a entrada do tenant não é gravada. Com <see cref="CacheEntryOptions.UseBloomFilter"/>, a
  /// chave também é acrescentada ao filtro de Bloom da instância.
  /// </remarks>
  /// <typeparam name="T">O tipo do valor.</typeparam>
  /// <param name="key">A chave da aplicação, sem o tenant.</param>
  /// <param name="value">O valor a guardar.</param>
  /// <param name="options">Opções da entrada. Padrão: <see cref="CacheEntryOptions.Default"/>.</param>
  /// <param name="cancellationToken">O token de cancelamento para a operação assíncrona. Opcional.</param>
  /// <returns>Uma tarefa que representa a operação assíncrona.</returns>
  /// <exception cref="InternalServerErrorException">Quando a chave ou as opções são inválidas (<c>Cache.*</c>).</exception>
  ValueTask SetAsync<T>(string key, T value, CacheEntryOptions? options = null, CancellationToken cancellationToken = default);

  /// <summary>
  /// Remove a entrada da chave, na memória desta instância, no nível distribuído e, com o backplane, na memória das
  /// demais instâncias.
  /// </summary>
  /// <remarks>
  /// A remoção é definitiva: a entrada removida não volta como valor vencido do fail-safe. Remover uma chave sem
  /// entrada não faz nada.
  /// </remarks>
  /// <param name="key">A chave da aplicação, sem o tenant.</param>
  /// <param name="scope">O escopo da entrada. Padrão: <see cref="ECacheScope.Tenant"/>.</param>
  /// <param name="cancellationToken">O token de cancelamento para a operação assíncrona. Opcional.</param>
  /// <returns>Uma tarefa que representa a operação assíncrona.</returns>
  /// <exception cref="InternalServerErrorException">Quando a chave é inválida ou, no escopo do tenant, não há tenant corrente (<c>Cache.Tenant.NotResolved</c>).</exception>
  ValueTask RemoveAsync(string key, ECacheScope scope = ECacheScope.Tenant, CancellationToken cancellationToken = default);

  /// <summary>
  /// Remove todas as entradas que têm a tag, no escopo informado.
  /// </summary>
  /// <remarks>
  /// No escopo do tenant, remove só as entradas do tenant corrente. As entradas deixam de ser devolvidas na hora; a
  /// remoção física acontece na próxima leitura de cada uma.
  /// </remarks>
  /// <param name="tag">A tag, a mesma informada em <see cref="CacheEntryOptions.Tags"/>.</param>
  /// <param name="scope">O escopo das entradas. Padrão: <see cref="ECacheScope.Tenant"/>.</param>
  /// <param name="cancellationToken">O token de cancelamento para a operação assíncrona. Opcional.</param>
  /// <returns>Uma tarefa que representa a operação assíncrona.</returns>
  /// <exception cref="InternalServerErrorException">Quando a tag é inválida ou, no escopo do tenant, não há tenant corrente (<c>Cache.Tenant.NotResolved</c>).</exception>
  ValueTask RemoveByTagAsync(string tag, ECacheScope scope = ECacheScope.Tenant, CancellationToken cancellationToken = default);

  /// <summary>
  /// Indica se as entradas do escopo podem ser lidas, gravadas e removidas agora.
  /// </summary>
  /// <remarks>
  /// Falso só no escopo <see cref="ECacheScope.Tenant"/>, com isolamento por tenant e sem tenant corrente. Serve para
  /// conferir antes de uma operação que não pode falhar no meio, como a invalidação depois do commit do
  /// <c>Tooark.Mediator.Caching</c>.
  /// </remarks>
  /// <param name="scope">O escopo a conferir.</param>
  /// <returns>Verdadeiro quando o escopo está disponível.</returns>
  /// <exception cref="InternalServerErrorException">Quando o escopo não existe (<c>Cache.ScopeNotSupported</c>).</exception>
  bool IsScopeAvailable(ECacheScope scope);
}
