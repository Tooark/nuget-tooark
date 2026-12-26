using System.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Polly;
using Polly.Retry;
using Tooark.Http.Interfaces;
using Tooark.Http.Internal;
using Tooark.Http.Options;

namespace Tooark.Http.Injections;

/// <summary>
/// Classe para adicionar o cliente HTTP do Tooark e a guarda de saída ao container de injeção de dependência.
/// </summary>
public static partial class TooarkDependencyInjection
{
  /// <summary>
  /// Momento em que a chamada começou, anotado no contexto dela.
  /// </summary>
  private static readonly ResiliencePropertyKey<long> StartedAt = new("Tooark.Http.StartedAt");

  /// <summary>
  /// Adiciona o <see cref="IHttpClientService"/> e o cliente nomeado do Tooark, com as opções lidas da seção
  /// <c>HttpClient</c>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// A seção é opcional. O cliente é registrado no <see cref="IHttpClientFactory"/> com o endereço base, o handler
  /// padrão de resiliência do <c>Microsoft.Extensions.Http.Resilience</c> configurado pelas opções e, quando ligada,
  /// a guarda de saída. Só o primeiro registro vale: chamar de novo não empilha outro handler de resiliência.
  /// </para>
  /// <para>
  /// A seção é lida aqui, no registro, com a configuração estrita: uma chave desconhecida falha já na chamada. Os
  /// valores são conferidos no início da aplicação (<c>ValidateOnStart</c>), com as opções finais: a seção, a ação e
  /// qualquer <c>services.Configure&lt;HttpClientOptions&gt;</c> ou <c>PostConfigure</c> da aplicação, que chegam ao
  /// endereço base, aos tempos limite, à resiliência e à guarda. Um valor inválido impede o host de subir; sem host, a
  /// falha chega na primeira injeção do serviço. <see cref="HttpClientOptions.Resilience"/> e
  /// <see cref="OutboundGuardOptions.Enabled"/> decidem no registro quais handlers o cliente tem: mudá-los num
  /// <c>Configure</c> à parte impede o host de subir, com <c>Options.HttpClient.RegistrationOnly;{opção}</c>.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o cliente HTTP adicionado.</returns>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">Quando a seção traz uma chave desconhecida, com a configuração estrita ligada.</exception>
  public static IServiceCollection AddTooarkHttpClient(
    this IServiceCollection services,
    IConfiguration configuration,
    Action<HttpClientOptions>? configure = null
  ) => AddClient(services, null, configuration, configure);

  /// <summary>
  /// Adiciona o <see cref="IHttpClientService"/> e o cliente nomeado do Tooark, sem ler a configuração da aplicação.
  /// </summary>
  /// <remarks>
  /// As opções são conferidas no início da aplicação, com as opções finais, como no registro com a configuração.
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o cliente HTTP adicionado.</returns>
  public static IServiceCollection AddTooarkHttpClient(this IServiceCollection services, Action<HttpClientOptions>? configure = null) =>
    AddClient(services, null, null, configure);

  /// <summary>
  /// Adiciona um cliente HTTP com nome, com as próprias opções lidas da seção <c>HttpClients:{nome}</c>, e o
  /// <see cref="IHttpClientService"/> dele como serviço com chave.
  /// </summary>
  /// <remarks>
  /// É o registro para quem chama mais de um destino com necessidades diferentes: cada nome tem o próprio endereço
  /// base, os próprios tempos limite, as próprias novas tentativas, o próprio circuito e a própria guarda de saída.
  /// O cliente padrão (<see cref="AddTooarkHttpClient(IServiceCollection, IConfiguration, Action{HttpClientOptions}?)"/>)
  /// não é alterado, e não precisa estar registrado. Resolva o serviço pela chave:
  /// <c>[FromKeyedServices("nome")] IHttpClientService http</c>, ou
  /// <c>provider.GetRequiredKeyedService&lt;IHttpClientService&gt;("nome")</c>.
  /// <para>
  /// O nome é também o do cliente no <see cref="IHttpClientFactory"/>: o que mais ele precisar (um cabeçalho fixo,
  /// um handler de autenticação) entra por <c>AddHttpClient("nome")</c>, depois deste registro. Por isso o nome não
  /// deve ser o de um cliente que a aplicação já registra com outra finalidade. Só o primeiro registro de cada nome
  /// vale: chamar de novo não empilha outro handler de resiliência.
  /// </para>
  /// <para>
  /// As opções do nome são conferidas no início da aplicação, com as opções finais, que incluem um
  /// <c>services.Configure&lt;HttpClientOptions&gt;("nome", ...)</c> ou <c>PostConfigure</c> da aplicação, como no
  /// cliente padrão. A seção é conferida aqui, no registro.
  /// </para>
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="name">Nome do cliente, que não pode ser o do cliente padrão (<see cref="HttpClientService.ClientName"/>).</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o cliente HTTP adicionado.</returns>
  /// <exception cref="ArgumentException">Quando o nome é vazio, só espaços, tem <c>:</c> ou é o do cliente padrão.</exception>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">Quando a seção traz uma chave desconhecida, com a configuração estrita ligada.</exception>
  public static IServiceCollection AddTooarkNamedHttpClient(
    this IServiceCollection services,
    string name,
    IConfiguration configuration,
    Action<HttpClientOptions>? configure = null
  ) => AddClient(services, ValidateName(name), configuration, configure);

  /// <summary>
  /// Adiciona um cliente HTTP com nome e o <see cref="IHttpClientService"/> dele como serviço com chave, sem ler a
  /// configuração da aplicação.
  /// </summary>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="name">Nome do cliente, que não pode ser o do cliente padrão (<see cref="HttpClientService.ClientName"/>).</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o cliente HTTP adicionado.</returns>
  /// <exception cref="ArgumentException">Quando o nome é vazio, só espaços, tem <c>:</c> ou é o do cliente padrão.</exception>
  public static IServiceCollection AddTooarkNamedHttpClient(
    this IServiceCollection services,
    string name,
    Action<HttpClientOptions>? configure = null
  ) => AddClient(services, ValidateName(name), null, configure);

  /// <summary>
  /// Adiciona a guarda de saída a um cliente HTTP nomeado ou tipado da aplicação.
  /// </summary>
  /// <remarks>
  /// Aqui a guarda entra ligada. O handler primário do cliente passa a ser um <see cref="SocketsHttpHandler"/> cujo
  /// <see cref="SocketsHttpHandler.ConnectCallback"/> resolve o nome, recusa os endereços bloqueados e conecta ao
  /// endereço conferido; um handler na requisição confere o IP literal do host e, quando a conexão não vai
  /// enxergar o destino (um proxy de saída, ou um handler primário que não é o da guarda), o próprio nome, resolvido
  /// pelo DNS da aplicação. Um <see cref="SocketsHttpHandler"/>
  /// já configurado é mantido, com o <c>ConnectCallback</c> trocado; um handler primário de outro tipo, como o
  /// <see cref="HttpClientHandler"/>, é substituído, e a configuração dele se perde. Chame este método <b>depois</b> do
  /// handler de resiliência e de qualquer configuração do handler primário: assim a recusa não é repetida nem
  /// contada no circuito, e nada substitui o handler da guarda.
  /// </remarks>
  /// <param name="builder">O construtor do cliente HTTP.</param>
  /// <param name="configure">Ação opcional para liberar hosts e redes.</param>
  /// <returns>O construtor do cliente HTTP com a guarda adicionada.</returns>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">Quando um host ou uma rede liberada é inválido.</exception>
  public static IHttpClientBuilder AddTooarkOutboundGuard(this IHttpClientBuilder builder, Action<OutboundGuardOptions>? configure = null)
  {
    ArgumentNullException.ThrowIfNull(builder);

    var options = new OutboundGuardOptions { Enabled = true };
    configure?.Invoke(options);

    // As listas são interpretadas aqui, uma vez, e uma entrada inválida falha no registro
    var policy = OutboundGuardPolicy.Create(options);

    // Desligar explicitamente continua possível, para a configuração de um ambiente sem a guarda
    return options.Enabled ? AddOutboundGuard(builder, _ => policy) : builder;
  }

  /// <summary>
  /// Confere a seção e registra o cliente nomeado, o serviço e a conferência das opções finais.
  /// </summary>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="name">O nome do cliente, ou nulo para o cliente padrão.</param>
  /// <param name="configuration">A configuração da aplicação, quando houver.</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções.</param>
  /// <returns>A coleção de serviços com o cliente HTTP adicionado.</returns>
  private static IServiceCollection AddClient(
    IServiceCollection services,
    string? name,
    IConfiguration? configuration,
    Action<HttpClientOptions>? configure
  )
  {
    ArgumentNullException.ThrowIfNull(services);

    // O cliente padrão lê a seção HttpClient; um cliente com nome, a própria seção em HttpClients
    var section = name is null ? HttpClientOptions.Section : $"{HttpClientOptions.NamedSection}:{name}";
    var clientName = name ?? HttpClientService.ClientName;

    // Carrega da configuração e aplica os overrides programáticos por cima
    void Apply(HttpClientOptions options)
    {
      if (configuration is not null)
      {
        StrictConfiguration.Bind(configuration, section, options);
      }

      configure?.Invoke(options);
    }

    // Confere a seção no registro: uma chave desconhecida falha aqui. A resiliência e a guarda decidem quais handlers
    // o cliente tem e ficam decididas aqui; os demais valores dependem das opções finais, que um Configure à parte
    // ainda completa, e são conferidos no início da aplicação
    var registered = new HttpClientOptions();
    Apply(registered);

    var resilience = registered.Resilience;
    var guard = registered.OutboundGuard.Enabled;

    // Os handlers do cliente nomeado se acumulam a cada registro: um segundo registro empilharia outro handler de
    // resiliência e multiplicaria as novas tentativas. O marcador do cliente padrão não tem chave; o de um cliente
    // com nome tem o nome como chave
    if (services.Any(descriptor => descriptor.ServiceType == typeof(ClientRegistration) && Equals(descriptor.ServiceKey, name)))
    {
      return services;
    }

    // As opções do cliente padrão não têm nome; as de um cliente com nome têm o nome dele
    var optionsName = name ?? Microsoft.Extensions.Options.Options.DefaultName;

    if (name is null)
    {
      services.AddSingleton<ClientRegistration>();
    }
    else
    {
      services.AddKeyedSingleton<ClientRegistration>(name);
    }

    services.AddOptions<HttpClientOptions>(optionsName).Configure(Apply);

    // Confere as opções finais do cliente no início da aplicação, e não na primeira requisição
    OptionsOnStart.Validate<HttpClientOptions>(services, options => Check(options, resilience, guard), optionsName);

    // O endereço base, os tempos limite, a resiliência e a guarda saem das opções finais, e não das conferidas no
    // registro: um Configure à parte chega ao cliente. O valor conferido no início fica congelado, e a recarga da
    // configuração não chega a um cliente criado depois
    var builder = services.AddHttpClient(clientName, (provider, client) =>
    {
      var options = Current(provider, optionsName);
      options.TryGetBaseAddress(out var baseAddress);

      client.BaseAddress = baseAddress;

      // Com a resiliência, os tempos limite são os do pipeline e o do serviço, que cobre a chamada inteira; sem
      // ela, o cliente aplica o total também a quem o usa direto pela fábrica
      client.Timeout = resilience
        ? Timeout.InfiniteTimeSpan
        : TimeSpan.FromSeconds(options.TotalTimeoutSeconds);
    });

    if (resilience)
    {
      builder.AddStandardResilienceHandler().Configure((options, provider) => Configure(options, Current(provider, optionsName)));
    }

    // Depois da resiliência, para ficar mais perto da conexão: a recusa da guarda chega ao handler de resiliência
    // como a exceção do Tooark, que ele não repete nem conta no circuito. A regra é montada uma vez, das opções finais
    if (guard)
    {
      services.AddKeyedSingleton(clientName, (provider, _) => OutboundGuardPolicy.Create(Current(provider, optionsName).OutboundGuard));
      AddOutboundGuard(builder, provider => provider.GetRequiredKeyedService<OutboundGuardPolicy>(clientName));
    }

    // O serviço não guarda estado por chamada e pede o cliente à fábrica a cada uso
    if (name is null)
    {
      services.TryAddSingleton<IHttpClientService, HttpClientService>();
    }
    else
    {
      services.TryAddKeyedSingleton<IHttpClientService>(name, (provider, _) => new HttpClientService(
        provider.GetRequiredService<IHttpClientFactory>(),
        provider.GetRequiredService<IOptionsMonitor<HttpClientOptions>>().Get(name),
        name));
    }

    return services;
  }

  /// <summary>
  /// Confere o nome de um cliente com nome.
  /// </summary>
  /// <param name="name">O nome informado.</param>
  /// <returns>O nome, sem alteração.</returns>
  /// <exception cref="ArgumentException">Quando o nome é vazio, só espaços, tem <c>:</c> ou é o do cliente padrão.</exception>
  private static string ValidateName(string name)
  {
    ArgumentException.ThrowIfNullOrWhiteSpace(name);

    // O nome vira um segmento da seção de configuração, onde os dois-pontos separam os níveis
    if (name.Contains(':'))
    {
      throw new ArgumentException("The client name cannot contain ':'.", nameof(name));
    }

    // O cliente padrão tem o próprio registro e a própria seção
    if (string.Equals(name, HttpClientService.ClientName, StringComparison.Ordinal))
    {
      throw new ArgumentException(
        $"'{HttpClientService.ClientName}' is the default client: register it with AddTooarkHttpClient.",
        nameof(name));
    }

    return name;
  }

  /// <summary>
  /// Lê as opções finais de um cliente, com o valor conferido no início, congelado.
  /// </summary>
  /// <param name="provider">O provedor de serviços.</param>
  /// <param name="optionsName">O nome das opções do cliente.</param>
  /// <returns>As opções finais, já conferidas, que a recarga da configuração não troca.</returns>
  private static HttpClientOptions Current(IServiceProvider provider, string optionsName) =>
    provider.GetRequiredService<IOptionsMonitor<HttpClientOptions>>().Get(optionsName);

  /// <summary>
  /// Confere as opções finais de um cliente e as duas escolhas decididas no registro.
  /// </summary>
  /// <param name="options">As opções finais.</param>
  /// <param name="resilience">Se o handler de resiliência foi registrado.</param>
  /// <param name="guard">Se a guarda de saída foi registrada.</param>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">
  /// Quando alguma opção é inválida, ou quando a resiliência ou a guarda mudaram fora do registro
  /// (<c>Options.HttpClient.RegistrationOnly;{opção}</c>).
  /// </exception>
  private static void Check(HttpClientOptions options, bool resilience, bool guard)
  {
    options.Validate();

    if (options.Resilience != resilience)
    {
      throw new Tooark.Exceptions.InternalServerErrorException($"Options.HttpClient.RegistrationOnly;{nameof(HttpClientOptions.Resilience)}");
    }

    if (options.OutboundGuard.Enabled != guard)
    {
      throw new Tooark.Exceptions.InternalServerErrorException(
        $"Options.HttpClient.RegistrationOnly;{nameof(HttpClientOptions.OutboundGuard)}.{nameof(OutboundGuardOptions.Enabled)}");
    }
  }

  /// <summary>
  /// Passa as opções do Tooark para o handler padrão de resiliência.
  /// </summary>
  /// <param name="resilience">As opções do handler padrão.</param>
  /// <param name="options">As opções já validadas.</param>
  private static void Configure(HttpStandardResilienceOptions resilience, HttpClientOptions options)
  {
    resilience.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(options.TotalTimeoutSeconds);
    resilience.AttemptTimeout.Timeout = TimeSpan.FromSeconds(options.AttemptTimeoutSeconds);

    if (options.RetryCount == 0)
    {
      // O Polly não aceita zero tentativas: a estratégia fica no pipeline sem tratar resultado algum
      resilience.Retry.ShouldHandle = static _ => PredicateResult.False();
    }
    else
    {
      resilience.Retry.MaxRetryAttempts = options.RetryCount;

      if (!options.RetryNonIdempotentMethods)
      {
        // O verbo sai do contexto, e não da resposta: uma falha de conexão ou um tempo limite não tem resposta.
        // O resultado segue contando no circuito, que fica antes desta decisão
        var shouldHandle = resilience.Retry.ShouldHandle;

        resilience.Retry.ShouldHandle = arguments =>
          IsNonIdempotent(arguments.Context.GetRequestMessage()?.Method ?? arguments.Outcome.Result?.RequestMessage?.Method)
            ? PredicateResult.False()
            : shouldHandle(arguments);
      }

      ReturnWhenRetryAfterDoesNotFit(resilience);
    }

    resilience.Retry.Delay = TimeSpan.FromMilliseconds(options.RetryDelayMilliseconds);

    resilience.CircuitBreaker.FailureRatio = options.CircuitBreakerFailureRatio;
    resilience.CircuitBreaker.MinimumThroughput = options.CircuitBreakerMinimumThroughput;
    resilience.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(options.CircuitBreakerSamplingSeconds);
    resilience.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(options.CircuitBreakerBreakSeconds);
  }

  /// <summary>
  /// Devolve na hora a resposta cujo <c>Retry-After</c> pede uma espera que não cabe no tempo que resta da chamada.
  /// </summary>
  /// <remarks>
  /// O handler padrão aceita a espera sem conferir: a chamada ficaria parada até o tempo total acabar, e a resposta que
  /// já tinha chegado se perderia em um tempo esgotado.
  /// </remarks>
  /// <param name="resilience">As opções do handler padrão.</param>
  private static void ReturnWhenRetryAfterDoesNotFit(HttpStandardResilienceOptions resilience)
  {
    // O handler não informa quando a chamada começou. Este gerador roda uma vez por chamada, antes da primeira
    // tentativa: anota o momento no contexto dela e devolve o tempo limite das opções
    resilience.TotalRequestTimeout.TimeoutGenerator = arguments =>
    {
      arguments.Context.Properties.Set(StartedAt, Stopwatch.GetTimestamp());

      return ValueTask.FromResult(resilience.TotalRequestTimeout.Timeout);
    };

    var shouldHandle = resilience.Retry.ShouldHandle;

    resilience.Retry.ShouldHandle = async arguments =>
      await shouldHandle(arguments).ConfigureAwait(false)
      && await RetryAfterFitsAsync(resilience, arguments).ConfigureAwait(false);
  }

  /// <summary>
  /// Indica se a espera pedida pelo <c>Retry-After</c> da resposta cabe no tempo que resta da chamada.
  /// </summary>
  /// <remarks>
  /// A espera sai do gerador do próprio handler, que lê as duas formas do cabeçalho (segundos e data). Quem troca esse
  /// gerador ou o do tempo limite num <c>PostConfigure</c> do handler fica com o que configurou.
  /// </remarks>
  /// <param name="resilience">As opções do handler padrão.</param>
  /// <param name="arguments">A tentativa que acabou.</param>
  /// <returns>Falso quando a espera não cabe no tempo que resta. Verdadeiro também quando nada pede espera.</returns>
  private static async ValueTask<bool> RetryAfterFitsAsync(
    HttpStandardResilienceOptions resilience,
    RetryPredicateArguments<HttpResponseMessage> arguments
  )
  {
    if (arguments.Outcome.Result?.Headers.RetryAfter is null
      || resilience.Retry.DelayGenerator is not { } delayGenerator
      || !arguments.Context.Properties.TryGetValue(StartedAt, out var startedAt))
    {
      return true;
    }

    var delay = await delayGenerator(new(arguments.Context, arguments.Outcome, arguments.AttemptNumber))
      .ConfigureAwait(false);

    // Sem espera própria, a nova tentativa segue a das opções
    return delay is null || Stopwatch.GetElapsedTime(startedAt) + delay < resilience.TotalRequestTimeout.Timeout;
  }

  /// <summary>
  /// Indica se o verbo não é idempotente: repetir a requisição pode repetir o efeito dela no serviço chamado.
  /// </summary>
  /// <param name="method">O verbo da requisição, quando conhecido.</param>
  /// <returns>Verdadeiro para POST e PATCH.</returns>
  private static bool IsNonIdempotent(HttpMethod? method) => method == HttpMethod.Post || method == HttpMethod.Patch;

  /// <summary>
  /// Registra os dois pontos da guarda no cliente: a conferência na conexão e a conferência na requisição.
  /// </summary>
  /// <param name="builder">O construtor do cliente HTTP.</param>
  /// <param name="policy">Lê a regra da guarda no provedor de serviços.</param>
  /// <returns>O construtor do cliente HTTP com a guarda adicionada.</returns>
  private static IHttpClientBuilder AddOutboundGuard(IHttpClientBuilder builder, Func<IServiceProvider, OutboundGuardPolicy> policy)
  {
    builder.Services.TryAddSingleton<IHostResolver, DnsHostResolver>();

    // O handler primário pode ser um HttpClientHandler, que não expõe o ConnectCallback; um
    // SocketsHttpHandler já configurado pela aplicação é mantido
    builder.UseSocketsHttpHandler((handler, provider) =>
      handler.ConnectCallback = new OutboundConnector(policy(provider), provider.GetRequiredService<IHostResolver>()).ConnectAsync);

    // O handler da requisição usa a mesma conferência do nome quando a conexão não vai enxergar o destino
    builder.AddHttpMessageHandler(provider =>
    {
      var rule = policy(provider);

      return new OutboundGuardHandler(rule, new OutboundConnector(rule, provider.GetRequiredService<IHostResolver>()));
    });

    return builder;
  }

  /// <summary>
  /// Marca que um cliente do Tooark já foi registrado na coleção de serviços: sem chave para o cliente padrão, com
  /// o nome como chave para um cliente com nome.
  /// </summary>
  private sealed class ClientRegistration;
}
