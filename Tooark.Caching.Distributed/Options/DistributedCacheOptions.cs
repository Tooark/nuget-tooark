using System.Text.RegularExpressions;
using StackExchange.Redis;
using Tooark.Exceptions;

namespace Tooark.Caching.Distributed.Options;

/// <summary>
/// Opções do nível distribuído do cache: o servidor RESP, o nome da instância, o backplane, a trava distribuída, os
/// tempos limite e o circuito.
/// </summary>
/// <remarks>
/// <para>
/// Lidas da seção <c>Cache:Distributed</c> (<see cref="Section"/>), com a configuração estrita: uma chave desconhecida
/// falha no startup com <c>Options.Configuration.UnknownKey</c>. A <c>Action&lt;DistributedCacheOptions&gt;</c> do
/// registro é aplicada por cima da seção.
/// </para>
/// <para>
/// <see cref="ConnectionString"/> e <see cref="InstanceName"/> são obrigatórias. As opções são validadas no registro,
/// com <c>Options.Cache.Distributed.*</c>: um valor fora da faixa ou uma connection string ilegível falha no startup, e
/// não na primeira leitura do cache.
/// </para>
/// <para>
/// Um <c>services.Configure&lt;DistributedCacheOptions&gt;</c> à parte também chega à conexão e ao motor, revalidado
/// quando eles são criados. <see cref="Backplane"/> e <see cref="DistributedLock"/> são a exceção: decididos no registro,
/// mudá-los fora dele falha com <c>Options.Cache.Distributed.RegistrationOnly</c>.
/// </para>
/// </remarks>
public sealed partial class DistributedCacheOptions
{
  #region Section

  /// <summary>
  /// Seção de configuração do nível distribuído, dentro da seção do cache.
  /// </summary>
  public const string Section = "Cache:Distributed";

  #endregion

  #region Constants

  /// <summary>
  /// Menor tempo limite aceito para uma operação no servidor, em milissegundos.
  /// </summary>
  public const int MinimumTimeoutMilliseconds = 100;

  /// <summary>
  /// Maior tempo limite aceito para uma operação no servidor e para a espera da trava, em milissegundos (um minuto).
  /// </summary>
  public const int MaximumTimeoutMilliseconds = 60_000;

  /// <summary>
  /// Maior tempo de circuito aberto aceito, em segundos (uma hora).
  /// </summary>
  public const int MaximumCircuitBreakerSeconds = 3_600;

  #endregion

  #region Properties

  /// <summary>
  /// Connection string do servidor RESP, no formato do StackExchange.Redis. Obrigatória: sem padrão.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Uma única conexão atende o cache, o backplane e a trava distribuída. O formato é o do StackExchange.Redis:
  /// <c>host:6379,password=...,ssl=true</c>, com vários hosts separados por vírgula num cluster. Vale para Redis,
  /// Valkey, Garnet, Amazon ElastiCache, Azure Cache for Redis e Google Memorystore, com senha ou chave de acesso na
  /// própria string; autenticação por token (Entra ID, IAM) não é coberta.
  /// </para>
  /// <para>
  /// <b>É um segredo:</b> a senha vai na string. Guarde-a num cofre (<c>Tooark.Secrets</c>) ou numa variável de
  /// ambiente, e nunca num <c>appsettings.json</c> versionado. A mensagem de erro de uma string ilegível
  /// (<c>Options.Cache.Distributed.ConnectionStringInvalid</c>) não traz o valor.
  /// </para>
  /// <para>
  /// Sem <c>abortConnect</c> na string, o Tooark usa <c>abortConnect=false</c>: a aplicação sobe com o servidor fora do
  /// ar, e a conexão se refaz sozinha quando ele volta. Com a conexão caída, os comandos falham na hora, sem fila de
  /// espera, e o cache segue com a memória da instância.
  /// </para>
  /// </remarks>
  public string? ConnectionString { get; set; }

  /// <summary>
  /// Nome da aplicação no servidor, que prefixa todas as chaves e nomeia o canal do backplane. Obrigatório: sem padrão.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Até 64 letras, dígitos, <c>.</c>, <c>-</c>, <c>_</c> ou <c>:</c>, começando e terminando com letra ou dígito. As
  /// instâncias com o mesmo nome compartilham as entradas e os avisos do backplane; nomes diferentes no mesmo servidor
  /// não se enxergam. Use o mesmo nome em todas as instâncias da aplicação (a API e o worker que leem os mesmos dados) e
  /// um nome por aplicação e por ambiente (<c>pedidos-prod</c>, <c>pedidos-hml</c>).
  /// </para>
  /// <para>
  /// Não há padrão porque um servidor compartilhado por duas aplicações sem o nome misturaria as chaves delas. Trocar o
  /// nome deixa o cache vazio para a aplicação, como num servidor novo.
  /// </para>
  /// </remarks>
  public string? InstanceName { get; set; }

  /// <summary>
  /// Liga o backplane, que avisa as demais instâncias das gravações e das remoções. Padrão: true.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Cada instância guarda uma cópia das entradas na própria memória. Ligado, uma gravação ou uma remoção numa instância
  /// é publicada no canal do servidor, e as demais descartam a cópia da memória e passam a ler o servidor: uma remoção
  /// vale para todas as instâncias em milissegundos. Exige pub/sub no servidor (Memcached não tem).
  /// </para>
  /// <para>
  /// Desligado, a cópia de uma instância continua valendo até vencer, mesmo depois de removida em outra; uma remoção por
  /// tag chega às demais instâncias em até 5 segundos, quando elas releem a marca da tag no servidor. Desligue só com
  /// uma instância, ou quando as demais podem servir o valor antigo pelo tempo da entrada.
  /// </para>
  /// <para>
  /// Decidido no registro, pela seção ou pela <c>Action</c>: um <c>Configure</c> à parte que o muda falha com
  /// <c>Options.Cache.Distributed.RegistrationOnly;Backplane</c>.
  /// </para>
  /// </remarks>
  public bool Backplane { get; set; } = true;

  /// <summary>
  /// Liga a trava distribuída contra stampede entre as instâncias. Padrão: true.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Ligada, só uma instância por vez roda o factory de uma chave sem valor: as demais esperam e leem do servidor o valor
  /// que ela gravou, até <see cref="LockTimeoutMilliseconds"/>. Desligada, a proteção contra stampede vale só dentro de
  /// cada instância, e N instâncias podem rodar o mesmo factory ao mesmo tempo.
  /// </para>
  /// <para>
  /// A trava usa scripts Lua (<c>EVAL</c>): no Garnet, suba o servidor com o Lua ligado (<c>--lua</c>) ou desligue a
  /// trava. Com o servidor fora do ar, a instância roda o factory sem a trava.
  /// </para>
  /// <para>
  /// Decidida no registro, pela seção ou pela <c>Action</c>: um <c>Configure</c> à parte que a muda falha com
  /// <c>Options.Cache.Distributed.RegistrationOnly;DistributedLock</c>.
  /// </para>
  /// </remarks>
  public bool DistributedLock { get; set; } = true;

  /// <summary>
  /// Tempo limite de cada operação no servidor, em milissegundos, de 100 a 60000. Padrão: 1000.
  /// </summary>
  /// <remarks>
  /// Uma leitura que passa do tempo conta como falha do servidor: a instância segue com a memória e, sem valor, roda o
  /// factory; uma gravação que passa do tempo deixa a entrada só na memória da instância. A falha abre o circuito
  /// (<see cref="CircuitBreakerSeconds"/>). Um tempo menor protege a latência da aplicação de um servidor lento; um
  /// maior tolera redes lentas e valores grandes.
  /// </remarks>
  public int TimeoutMilliseconds { get; set; } = 1_000;

  /// <summary>
  /// Quanto tempo uma instância espera a trava de outra, em milissegundos, de 100 a 60000. Padrão: 5000.
  /// </summary>
  /// <remarks>
  /// Enquanto outra instância roda o factory da chave, esta espera até esse tempo para ler o valor que ela gravar.
  /// Passado o tempo, roda o próprio factory, sem a trava. Um tempo maior que o factory mais lento evita execuções
  /// repetidas; um menor limita quanto uma requisição espera por outra instância. Só vale com
  /// <see cref="DistributedLock"/> ligado.
  /// </remarks>
  public int LockTimeoutMilliseconds { get; set; } = 5_000;

  /// <summary>
  /// Quanto tempo, em segundos, a instância deixa de usar o servidor depois de uma falha, de 0 a 3600. Padrão: 5.
  /// </summary>
  /// <remarks>
  /// Depois de uma falha de leitura, gravação ou do backplane, a instância segue só com a memória por esse tempo, sem
  /// tentar o servidor a cada chamada: um servidor fora do ar não acrescenta o tempo limite a cada requisição. Nesse
  /// tempo, as instâncias podem divergir. Zero desliga o circuito: toda chamada tenta o servidor.
  /// </remarks>
  public int CircuitBreakerSeconds { get; set; } = 5;

  #endregion

  #region Validate

  /// <summary>
  /// Valida as opções, falhando no startup quando um valor está ausente, ilegível ou fora da faixa.
  /// </summary>
  /// <exception cref="InternalServerErrorException">Quando alguma opção é inválida.</exception>
  public void Validate()
  {
    // O valor nunca vai na mensagem: a connection string carrega a senha
    if (string.IsNullOrWhiteSpace(ConnectionString))
    {
      throw new InternalServerErrorException("Options.Cache.Distributed.ConnectionStringRequired");
    }

    CreateConfiguration();

    if (string.IsNullOrWhiteSpace(InstanceName))
    {
      throw new InternalServerErrorException("Options.Cache.Distributed.InstanceNameRequired");
    }

    if (!InstanceNameRegex().IsMatch(InstanceName))
    {
      throw new InternalServerErrorException($"Options.Cache.Distributed.InstanceNameInvalid;{InstanceName}");
    }

    if (TimeoutMilliseconds is < MinimumTimeoutMilliseconds or > MaximumTimeoutMilliseconds)
    {
      throw new InternalServerErrorException(
        $"Options.Cache.Distributed.TimeoutInvalid;{MinimumTimeoutMilliseconds};{MaximumTimeoutMilliseconds}");
    }

    if (LockTimeoutMilliseconds is < MinimumTimeoutMilliseconds or > MaximumTimeoutMilliseconds)
    {
      throw new InternalServerErrorException(
        $"Options.Cache.Distributed.LockTimeoutInvalid;{MinimumTimeoutMilliseconds};{MaximumTimeoutMilliseconds}");
    }

    if (CircuitBreakerSeconds is < 0 or > MaximumCircuitBreakerSeconds)
    {
      throw new InternalServerErrorException($"Options.Cache.Distributed.CircuitBreakerInvalid;0;{MaximumCircuitBreakerSeconds}");
    }
  }

  #endregion

  #region Internal Methods

  /// <summary>
  /// Interpreta a connection string e aplica os padrões do Tooark para a conexão.
  /// </summary>
  /// <returns>As opções da conexão.</returns>
  /// <exception cref="InternalServerErrorException">Quando a string não é legível ou não tem nenhum host.</exception>
  internal ConfigurationOptions CreateConfiguration()
  {
    ConfigurationOptions configuration;

    try
    {
      configuration = ConfigurationOptions.Parse(ConnectionString!);
    }
    catch (Exception)
    {
      // Qualquer falha da leitura, e a exceção original fica de fora: a mensagem dela pode citar o trecho com a senha
      throw new InternalServerErrorException("Options.Cache.Distributed.ConnectionStringInvalid");
    }

    if (configuration.EndPoints.Count == 0)
    {
      throw new InternalServerErrorException("Options.Cache.Distributed.ConnectionStringInvalid");
    }

    // A aplicação sobe com o servidor fora do ar e a conexão se refaz sozinha, a menos que a string diga outra coisa
    if (!ConnectionString!.Contains("abortConnect", StringComparison.OrdinalIgnoreCase))
    {
      configuration.AbortOnConnectFail = false;
    }

    // Com a conexão caída, o comando falha na hora: o cache segue com a memória, em vez de cada chamada esperar o tempo
    // limite numa fila
    configuration.BacklogPolicy = BacklogPolicy.FailFast;

    return configuration;
  }

  #endregion

  #region Private Methods

  /// <summary>
  /// Expressão do nome da instância.
  /// </summary>
  [GeneratedRegex("^[A-Za-z0-9](?:[A-Za-z0-9._:-]{0,62}[A-Za-z0-9])?$", RegexOptions.None, matchTimeoutMilliseconds: 250)]
  private static partial Regex InstanceNameRegex();

  #endregion
}
