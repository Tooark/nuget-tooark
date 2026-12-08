using Tooark.Caching.Enums;
using Tooark.Exceptions;

namespace Tooark.Caching.Options;

/// <summary>
/// Opções do cache: tempo das entradas, cache negativo, variação aleatória, atualização antecipada, fail-safe,
/// isolamento por tenant e filtro de Bloom.
/// </summary>
/// <remarks>
/// <para>
/// Lidas da seção <c>Cache</c> (<see cref="Section"/>), com a configuração estrita: uma chave desconhecida falha no
/// registro com <c>Options.Configuration.UnknownKey</c>. A subseção <c>Cache:Distributed</c> é do
/// <c>Tooark.Caching.Distributed</c>, que a confere com as próprias opções. A <c>Action&lt;CacheOptions&gt;</c> do
/// registro é aplicada por cima da seção, e um <c>services.Configure&lt;CacheOptions&gt;</c> ou <c>PostConfigure</c>
/// da aplicação também chega ao motor.
/// </para>
/// <para>
/// Só <see cref="DefaultDurationSeconds"/> é obrigatória. As opções finais são conferidas no início da aplicação,
/// com <c>Options.Cache.*</c>: um valor ausente ou fora da faixa impede o host de subir, e não espera a primeira
/// leitura do cache. Sem host, a falha chega no primeiro uso.
/// </para>
/// </remarks>
public sealed class CacheOptions
{
  #region Section

  /// <summary>
  /// Seção de configuração do cache.
  /// </summary>
  public const string Section = "Cache";

  /// <summary>
  /// Subseção do nível distribuído, lida pelo <c>Tooark.Caching.Distributed</c> e ignorada na leitura desta seção.
  /// </summary>
  internal const string DistributedSection = "Distributed";

  #endregion

  #region Constants

  /// <summary>
  /// Maior tempo de entrada aceito, em segundos (365 dias).
  /// </summary>
  public const int MaximumDurationSeconds = 31_536_000;

  /// <summary>
  /// Maior tempo do cache negativo aceito, em segundos (um dia).
  /// </summary>
  public const int MaximumNegativeDurationSeconds = 86_400;

  /// <summary>
  /// Maior fração de variação aleatória aceita (50% do tempo da entrada).
  /// </summary>
  public const double MaximumJitterRatio = 0.5;

  #endregion

  #region Properties

  /// <summary>
  /// Tempo padrão das entradas, em segundos, de 1 a 31536000 (365 dias). Obrigatório: sem padrão.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Vale para toda entrada sem <see cref="CacheEntryOptions.Duration"/>. Passado o tempo, a próxima leitura busca o
  /// valor de novo na origem. É também o quanto um dado alterado na origem pode continuar sendo servido quando a
  /// aplicação não remove a chave, ou quando uma leitura concorrente guarda o valor antigo depois da remoção.
  /// </para>
  /// <para>
  /// Não há padrão porque o tempo certo depende do quanto o dado pode ficar desatualizado: sem a chave, o início da
  /// aplicação falha com <c>Options.Cache.DefaultDurationRequired</c>; fora da faixa, com
  /// <c>Options.Cache.DefaultDurationInvalid</c>.
  /// </para>
  /// </remarks>
  public int DefaultDurationSeconds { get; set; }

  /// <summary>
  /// Tempo do cache negativo, em segundos, de 1 a 86400 (um dia). Padrão: 30.
  /// </summary>
  /// <remarks>
  /// Por quanto tempo a resposta "não existe" (<see cref="CacheResult{T}.NotFound"/>) vale, quando a entrada não
  /// informa <see cref="CacheEntryOptions.NegativeDuration"/>. As consultas por uma chave inexistente deixam de chegar
  /// à origem nesse tempo; em troca, um registro criado logo depois continua sendo respondido como inexistente até o
  /// tempo acabar, a menos que a aplicação remova a chave ao criá-lo.
  /// </remarks>
  public int NegativeDurationSeconds { get; set; } = 30;

  /// <summary>
  /// Fração do tempo da entrada usada como acréscimo aleatório, de 0 a 0.5. Padrão: 0.1 (até 10% a mais).
  /// </summary>
  /// <remarks>
  /// Cada gravação dura o tempo da entrada mais um acréscimo sorteado entre zero e esta fração do tempo, na memória e
  /// no nível distribuído: com 300 segundos e 0.1, a entrada dura entre 300 e 330 segundos. Assim as entradas gravadas
  /// juntas (no startup, depois de uma limpeza) não vencem juntas e não levam todas as consultas à origem no mesmo
  /// instante. Vale também para o cache negativo. Zero desliga o acréscimo.
  /// </remarks>
  public double JitterRatio { get; set; } = 0.1;

  /// <summary>
  /// Liga a atualização antecipada das entradas. Padrão: false.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Ligada, uma leitura feita depois de <see cref="EagerRefreshThreshold"/> do tempo da entrada devolve o valor
  /// guardado e roda o factory em segundo plano: a chave muito lida é renovada antes de vencer, sem que nenhuma
  /// leitura espere pela origem. Uma entrada pode ligar ou desligar só para si com
  /// <see cref="CacheEntryOptions.EagerRefresh"/>.
  /// </para>
  /// <para>
  /// O factory em segundo plano roda depois de a chamada ter retornado. Um factory que usa serviços com escopo de quem
  /// chamou, como o <c>DbContext</c> da requisição, falha ou disputa o contexto com a própria requisição. Ligue só
  /// para factories que não dependem do escopo de quem chamou.
  /// </para>
  /// </remarks>
  public bool EagerRefresh { get; set; }

  /// <summary>
  /// Fração do tempo da entrada a partir da qual a leitura dispara a atualização antecipada, maior que 0 e menor que
  /// 1. Padrão: 0.9.
  /// </summary>
  /// <remarks>
  /// Com 0.9 e uma entrada de 10 minutos, a primeira leitura depois de 9 minutos dispara a atualização. Um valor menor
  /// renova mais cedo e consulta mais a origem. Só vale com a atualização antecipada ligada.
  /// </remarks>
  public double EagerRefreshThreshold { get; set; } = 0.9;

  /// <summary>
  /// Fail-safe: o valor vencido devolvido quando a origem falha. Padrão: ligado.
  /// </summary>
  /// <remarks>Lido de <c>Cache:FailSafe</c>. Veja <see cref="CacheFailSafeOptions"/>.</remarks>
  public CacheFailSafeOptions FailSafe { get; set; } = new();

  /// <summary>
  /// Separa as entradas por tenant quando há um <c>ITenantProvider</c> registrado. Padrão: true.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Ligado, cada entrada no escopo <see cref="ECacheScope.Tenant"/> leva o tenant corrente na chave, e um tenant nunca
  /// lê a entrada de outro. Sem tenant corrente, a entrada do tenant não é lida nem gravada, e a remoção falha com
  /// <c>Cache.Tenant.NotResolved</c>. Sem <c>ITenantProvider</c> registrado, não há tenant a separar e todas as
  /// entradas são compartilhadas.
  /// </para>
  /// <para>
  /// Desligado, todas as entradas são compartilhadas por todos os tenants, inclusive as do escopo
  /// <see cref="ECacheScope.Tenant"/>: a aplicação passa a responder por pôr o tenant na chave dos dados de cada tenant.
  /// </para>
  /// </remarks>
  public bool TenantScope { get; set; } = true;

  /// <summary>
  /// Filtro de Bloom da instância. Padrão: desligado.
  /// </summary>
  /// <remarks>Lido de <c>Cache:Bloom</c>. Veja <see cref="CacheBloomOptions"/>.</remarks>
  public CacheBloomOptions Bloom { get; set; } = new();

  #endregion

  #region Validate

  /// <summary>
  /// Valida as opções, falhando no startup quando um valor está ausente ou fora da faixa.
  /// </summary>
  /// <exception cref="InternalServerErrorException">Quando alguma opção é inválida.</exception>
  public void Validate()
  {
    // Zero é o valor de quem não configurou a chave: a mensagem aponta a chave ausente, e não a faixa
    if (DefaultDurationSeconds == 0)
    {
      throw new InternalServerErrorException("Options.Cache.DefaultDurationRequired");
    }

    OptionsGuard.Range("Options.Cache.DefaultDurationInvalid", DefaultDurationSeconds, 1, MaximumDurationSeconds);
    OptionsGuard.Range("Options.Cache.NegativeDurationInvalid", NegativeDurationSeconds, 1, MaximumNegativeDurationSeconds);

    // O double.NaN falha nas duas comparações, por isso a faixa é conferida pela forma positiva
    if (!(JitterRatio >= 0 && JitterRatio <= MaximumJitterRatio))
    {
      throw new InternalServerErrorException("Options.Cache.JitterRatioInvalid");
    }

    if (!(EagerRefreshThreshold > 0 && EagerRefreshThreshold < 1))
    {
      throw new InternalServerErrorException("Options.Cache.EagerRefreshThresholdInvalid");
    }

    // A seção vazia no JSON ("FailSafe": null) chega como nula: o padrão continua valendo
    FailSafe ??= new();
    Bloom ??= new();

    FailSafe.Validate();
    Bloom.Validate();
  }

  #endregion
}
