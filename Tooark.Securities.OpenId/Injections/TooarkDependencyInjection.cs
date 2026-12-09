using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Tooark.Exceptions;
using Tooark.Securities.OpenId.Internal;
using Tooark.Securities.OpenId.Options;

namespace Tooark.Securities.OpenId.Injections;

/// <summary>
/// Classe para adicionar os serviços de OpenID Connect ao container de injeção de dependência.
/// </summary>
/// <remarks>
/// O pacote configura os handlers nativos do ASP.NET Core (<c>OpenIdConnect</c>, <c>JwtBearer</c> e cookie) com
/// os padrões Tooark — nenhum fluxo do protocolo é implementado aqui. Cada provedor é lido da subseção
/// <c>OpenId:{nome}</c> e registrado como esquema de autenticação com o mesmo nome.
/// </remarks>
public static partial class TooarkDependencyInjection
{
  #region Generic Provider

  /// <summary>
  /// Adiciona o login interativo (handler <c>OpenIdConnect</c> + cookie) de um provedor OpenID Connect genérico.
  /// </summary>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="name">Nome do provedor: subseção <c>OpenId:{nome}</c> e esquema de autenticação.</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções do provedor.</param>
  /// <returns>A coleção de serviços com o provedor adicionado.</returns>
  public static IServiceCollection AddTooarkOpenIdSso(
    this IServiceCollection services,
    IConfiguration configuration,
    string name,
    Action<OpenIdOptions>? configure = null
  ) => services.AddTooarkOpenIdSso<OpenIdOptions>(configuration, name, configure);

  /// <summary>
  /// Adiciona o login interativo (handler <c>OpenIdConnect</c> + cookie) de um provedor OpenID Connect com
  /// opções personalizadas — o caminho para criar um preset próprio.
  /// </summary>
  /// <typeparam name="TOptions">Tipo das opções do provedor, derivado de <see cref="OpenIdOptions"/>.</typeparam>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="name">Nome do provedor: subseção <c>OpenId:{nome}</c> e esquema de autenticação.</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções do provedor.</param>
  /// <returns>A coleção de serviços com o provedor adicionado.</returns>
  /// <remarks>
  /// O esquema padrão de autenticação passa a ser o cookie e o esquema padrão de desafio passa a ser este
  /// provedor, a menos que a aplicação já os tenha definido — o primeiro provedor registrado vence. Quando
  /// <see cref="OpenIdOptions.SignInScheme"/> não é informado, o cookie padrão é registrado uma única vez,
  /// compartilhado por todos os provedores. Cada provedor responde nos próprios caminhos de retorno, derivados do
  /// nome quando não informados; o registro falha quando um deles já é atendido por outro provedor registrado
  /// pelo pacote. Provedores que a aplicação registra direto com <c>AddOpenIdConnect</c> ficam fora dessa
  /// conferência.
  /// </remarks>
  /// <exception cref="InternalServerErrorException">Quando as opções do provedor são inválidas.</exception>
  /// <exception cref="InternalServerErrorException">Quando um caminho de retorno já é atendido por outro provedor do pacote.</exception>
  /// <exception cref="InternalServerErrorException">No startup, quando <see cref="OpenIdOptions.RequirePersistentKeyStorage"/> está ligado e não há armazenamento de chaves do Data Protection.</exception>
  public static IServiceCollection AddTooarkOpenIdSso<TOptions>(
    this IServiceCollection services,
    IConfiguration configuration,
    string name,
    Action<TOptions>? configure = null
  ) where TOptions : OpenIdOptions, new()
    => AddTooarkOpenIdSsoCore(services, configuration, name, configure, ContainerEnvironment.IsRunningInContainer());

  /// <summary>
  /// Adiciona o login interativo com o ambiente já resolvido, para os testes fixarem se há contêiner ou não.
  /// </summary>
  /// <typeparam name="TOptions">Tipo das opções do provedor, derivado de <see cref="OpenIdOptions"/>.</typeparam>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="name">Nome do provedor: subseção <c>OpenId:{nome}</c> e esquema de autenticação.</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções do provedor.</param>
  /// <param name="runningInContainer">Indica se a aplicação roda em contêiner, o que liga o aviso por padrão.</param>
  /// <returns>A coleção de serviços com o provedor adicionado.</returns>
  /// <exception cref="InternalServerErrorException">Quando as opções do provedor são inválidas.</exception>
  /// <exception cref="InternalServerErrorException">Quando um caminho de retorno já é atendido por outro provedor do pacote.</exception>
  internal static IServiceCollection AddTooarkOpenIdSsoCore<TOptions>(
    IServiceCollection services,
    IConfiguration configuration,
    string name,
    Action<TOptions>? configure,
    bool runningInContainer
  ) where TOptions : OpenIdOptions, new()
  {
    // Carrega e valida as opções (falha no startup, não no primeiro login)
    var options = BindOptions(configuration, name, configure, interactive: true);

    // Caminhos de retorno: cada um com um único dono, conferido antes de qualquer registro
    AddCallbackPathMarkers(services, name, options);

    // Armazenamento das chaves que protegem o state, a correlação e a sessão: trava ou aviso no startup
    AddKeyStorageGuard(services, name, options.RequirePersistentKeyStorage, runningInContainer);

    // Sessão: cookie padrão do pacote ou o esquema que a aplicação já registrou
    var signInScheme = options.SignInScheme ?? CookieAuthenticationDefaults.AuthenticationScheme;
    var builder = services.AddAuthentication();

    if (options.SignInScheme is null)
    {
      AddDefaultCookieOnce(services, builder);
    }

    // Esquemas padrão: só quando a aplicação ainda não definiu (o primeiro provedor registrado vence)
    services.Configure<AuthenticationOptions>(authentication =>
    {
      authentication.DefaultScheme ??= signInScheme;
      authentication.DefaultChallengeScheme ??= name;
    });

    // Handler interativo com os padrões Tooark
    builder.AddOpenIdConnect(name, options.DisplayName ?? name, options.ConfigureHandler);

    // O segredo dos presets é conferido no início, nas opções finais do handler
    if (options.RequiresClientSecret)
    {
      services.AddSingleton<IValidateOptions<OpenIdConnectOptions>>(new OpenIdClientSecretValidator(name));
      services.AddOptions<OpenIdConnectOptions>(name).ValidateOnStart();
    }

    GuardRegistrationOnly<TOptions, OpenIdConnectOptions>(services, configuration, name);

    return services;
  }

  /// <summary>
  /// Adiciona a validação de token de API (handler <c>JwtBearer</c>) de um provedor OpenID Connect genérico.
  /// </summary>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="name">Nome do provedor: subseção <c>OpenId:{nome}</c> e esquema de autenticação.</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções do provedor.</param>
  /// <returns>A coleção de serviços com o provedor adicionado.</returns>
  public static IServiceCollection AddTooarkOpenIdBearer(
    this IServiceCollection services,
    IConfiguration configuration,
    string name,
    Action<OpenIdOptions>? configure = null
  ) => services.AddTooarkOpenIdBearer<OpenIdOptions>(configuration, name, configure);

  /// <summary>
  /// Adiciona a validação de token de API (handler <c>JwtBearer</c>) de um provedor OpenID Connect com opções
  /// personalizadas — o caminho para criar um preset próprio.
  /// </summary>
  /// <typeparam name="TOptions">Tipo das opções do provedor, derivado de <see cref="OpenIdOptions"/>.</typeparam>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="name">Nome do provedor: subseção <c>OpenId:{nome}</c> e esquema de autenticação.</param>
  /// <param name="configure">Ação opcional para configurar programaticamente as opções do provedor.</param>
  /// <returns>A coleção de serviços com o provedor adicionado.</returns>
  /// <remarks>
  /// O esquema padrão de autenticação passa a ser este provedor, a menos que a aplicação já o tenha definido —
  /// o primeiro provedor registrado vence.
  /// </remarks>
  /// <exception cref="InternalServerErrorException">Quando as opções do provedor são inválidas.</exception>
  public static IServiceCollection AddTooarkOpenIdBearer<TOptions>(
    this IServiceCollection services,
    IConfiguration configuration,
    string name,
    Action<TOptions>? configure = null
  ) where TOptions : OpenIdOptions, new()
  {
    // Carrega e valida as opções (falha no startup, não na primeira requisição)
    var options = BindOptions(configuration, name, configure, interactive: false);
    var builder = services.AddAuthentication();

    // Esquema padrão: só quando a aplicação ainda não definiu (o primeiro provedor registrado vence)
    services.Configure<AuthenticationOptions>(authentication =>
    {
      authentication.DefaultScheme ??= name;
    });

    // Handler de API com os padrões Tooark
    builder.AddJwtBearer(name, options.ConfigureHandler);

    GuardRegistrationOnly<TOptions, JwtBearerOptions>(services, configuration, name);

    return services;
  }

  #endregion

  #region Internal Methods

  /// <summary>
  /// Carrega as opções do provedor da subseção <c>OpenId:{nome}</c>, aplica os overrides programáticos e valida.
  /// </summary>
  /// <typeparam name="TOptions">Tipo das opções do provedor.</typeparam>
  /// <param name="configuration">Configuração da aplicação (IConfiguration).</param>
  /// <param name="name">Nome do provedor.</param>
  /// <param name="configure">Ação opcional de configuração programática.</param>
  /// <param name="interactive">Indica se as opções alimentam o handler interativo (true) ou o de API (false).</param>
  /// <returns>Opções carregadas e validadas.</returns>
  /// <exception cref="InternalServerErrorException">Quando o nome está vazio ou as opções são inválidas.</exception>
  internal static TOptions BindOptions<TOptions>(
    IConfiguration configuration,
    string name,
    Action<TOptions>? configure,
    bool interactive
  ) where TOptions : OpenIdOptions, new()
  {
    // O nome identifica a subseção e o esquema: sem ele não há como registrar
    if (string.IsNullOrWhiteSpace(name))
    {
      throw new InternalServerErrorException("Options.OpenId.NameNotConfigured");
    }

    // Carrega da configuração e aplica os overrides programáticos por cima; o nome vem antes, para que os
    // caminhos derivados e a ação configure já o enxerguem. O segredo exigido pelos presets é conferido no início,
    // nas opções finais do handler, que um PostConfigure da aplicação ainda completa
    var options = new TOptions { Name = name, ClientSecretCheckedOnStart = interactive };
    StrictConfiguration.Bind(configuration, SectionName(name), options);
    configure?.Invoke(options);

    // Valida com o handler em vista, para que a mensagem aponte o que falta
    options.Validate(interactive);

    return options;
  }

  /// <summary>
  /// Obtém o caminho da subseção de configuração do provedor.
  /// </summary>
  /// <param name="name">Nome do provedor.</param>
  /// <returns>Caminho no formato <c>OpenId:{nome}</c>.</returns>
  internal static string SectionName(string name) => $"{OpenIdOptions.Section}:{name}";

  /// <summary>
  /// Registra a conferência, no início da aplicação, das opções que só este registro lê.
  /// </summary>
  /// <remarks>
  /// As opções do provedor montam o handler no registro e não passam pelo sistema de options. Um
  /// <c>services.Configure</c> ou <c>PostConfigure</c> delas, com ou sem nome, do tipo do registro ou de
  /// <see cref="OpenIdOptions"/>, impede o host de subir com <c>Options.OpenId.ConfigureNotRead;{tipo}</c>, e uma fonte
  /// de configuração adicionada depois do registro que muda a subseção <c>OpenId:{nome}</c> também, com
  /// <c>Options.OpenId.RegistrationOnly;{chave}</c>, em vez de serem ignorados. Sem host, como numa aplicação de console
  /// que monta o <c>ServiceProvider</c> por conta própria, isso é conferido quando as opções do handler são montadas, no
  /// primeiro login ou na primeira requisição autenticada, ou antes, quando a aplicação chama
  /// <c>IStartupValidator.Validate()</c> logo depois de montar o container.
  /// </remarks>
  /// <typeparam name="TOptions">Tipo das opções do provedor.</typeparam>
  /// <typeparam name="THandlerOptions">Tipo das opções do handler que o registro montou.</typeparam>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="configuration">Configuração lida pelo registro.</param>
  /// <param name="name">Nome do provedor.</param>
  private static void GuardRegistrationOnly<TOptions, THandlerOptions>(IServiceCollection services, IConfiguration configuration, string name)
    where TOptions : OpenIdOptions, new()
    where THandlerOptions : class
  {
    RegistrationOnlyOptions.Guard<TOptions>(
      services,
      configuration,
      SectionName(name),
      "Options.OpenId.RegistrationOnly",
      "Options.OpenId.ConfigureNotRead");

    // Sem host, a conferência roda quando as opções do handler são montadas
    RegistrationOnlyOptions.CheckOnFirstUse<TOptions, THandlerOptions>(services, name);

    // Um preset tem o próprio tipo; um Configure do tipo base também não seria lido
    if (typeof(TOptions) != typeof(OpenIdOptions))
    {
      RegistrationOnlyOptions.RejectConfigure<OpenIdOptions>(services, "Options.OpenId.ConfigureNotRead");
      RegistrationOnlyOptions.CheckOnFirstUse<OpenIdOptions, THandlerOptions>(services, name);
    }
  }

  /// <summary>
  /// Registra o esquema de cookie padrão uma única vez, para que vários provedores compartilhem a mesma sessão.
  /// </summary>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="builder">Builder de autenticação.</param>
  /// <remarks>
  /// Registrar o mesmo esquema duas vezes falha apenas quando as opções de autenticação são construídas — na
  /// primeira requisição, longe do ponto que causou o problema. O marcador evita a duplicidade no registro.
  /// </remarks>
  private static void AddDefaultCookieOnce(IServiceCollection services, AuthenticationBuilder builder)
  {
    // Já registrado por outro provedor deste pacote
    if (services.Any(descriptor => descriptor.ServiceType == typeof(OpenIdCookieSchemeMarker)))
    {
      return;
    }

    services.AddSingleton<OpenIdCookieSchemeMarker>();
    builder.AddCookie();
  }

  /// <summary>
  /// Registra um marcador para cada caminho de retorno do provedor, recusando um caminho que outro provedor do
  /// pacote já atende.
  /// </summary>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="name">Nome do provedor (esquema).</param>
  /// <param name="options">Opções já validadas do provedor.</param>
  /// <remarks>
  /// O handler que recebe o retorno de outro esquema não consegue abrir o <c>state</c> (a proteção é por esquema)
  /// e falha o login em vez de passar a requisição adiante — e isso só apareceria no primeiro login. Os três
  /// caminhos (<see cref="OpenIdOptions.CallbackPath"/>, <see cref="OpenIdOptions.SignedOutCallbackPath"/> e
  /// <see cref="OpenIdOptions.RemoteSignOutPath"/>) de todos os provedores são comparados entre si, inclusive os de
  /// um mesmo provedor, sem diferenciar maiúsculas, como o ASP.NET Core compara o caminho da requisição. O handler
  /// de API não tem caminhos de retorno e não deixa marcador.
  /// </remarks>
  /// <exception cref="InternalServerErrorException">Quando um dos caminhos já tem dono.</exception>
  private static void AddCallbackPathMarkers(IServiceCollection services, string name, OpenIdOptions options)
  {
    // Caminhos já registrados por outros provedores deste pacote
    var claimed = services
      .Where(descriptor => descriptor.ServiceType == typeof(OpenIdCallbackPathMarker) && !descriptor.IsKeyedService)
      .Select(descriptor => descriptor.ImplementationInstance)
      .OfType<OpenIdCallbackPathMarker>()
      .ToList();

    var markers = new List<OpenIdCallbackPathMarker>();
    string[] paths = [options.ResolveCallbackPath(), options.ResolveSignedOutCallbackPath(), options.ResolveRemoteSignOutPath()];

    foreach (var path in paths)
    {
      var owner = claimed
        .Concat(markers)
        .FirstOrDefault(marker => string.Equals(marker.Path, path, StringComparison.OrdinalIgnoreCase));

      if (owner is not null)
      {
        throw new InternalServerErrorException($"Options.OpenId.CallbackPath.Duplicate;{path};{owner.Scheme}");
      }

      markers.Add(new OpenIdCallbackPathMarker(path, name));
    }

    // Só registra depois de conferir os três, para não deixar marcadores de um provedor recusado
    foreach (var marker in markers)
    {
      services.AddSingleton(marker);
    }
  }

  /// <summary>
  /// Registra a conferência do armazenamento de chaves do Data Protection para um provedor interativo.
  /// </summary>
  /// <remarks>
  /// A conferência fica para o startup porque o armazenamento pode ser registrado depois desta chamada
  /// (<c>AddTooarkDataProtection</c> ou <c>services.AddDataProtection().PersistKeysTo*</c>). Com <c>true</c>, a
  /// falta do repositório lança <c>Options.OpenId.KeyStorageNotConfigured;{nome}</c>; sem valor e em contêiner, sai
  /// um aviso; com <c>false</c>, o provedor só cala o aviso dos demais. A validação só é registrada quando há o que
  /// conferir, e uma vez só para todos os provedores.
  /// </remarks>
  /// <param name="services">Coleção de serviços.</param>
  /// <param name="name">Nome do provedor (esquema).</param>
  /// <param name="required">Valor de <see cref="OpenIdOptions.RequirePersistentKeyStorage"/> do provedor.</param>
  /// <param name="runningInContainer">Indica se a aplicação roda em contêiner.</param>
  private static void AddKeyStorageGuard(IServiceCollection services, string name, bool? required, bool runningInContainer)
  {
    switch (required)
    {
      case true:
        services.Configure<OpenIdKeyStorageOptions>(storage =>
        {
          storage.Informed = true;
          storage.RequiredBy.Add(name);
        });
        break;

      case false:
        // Quem aceita o risco não registra a validação, mas cala o aviso de outro provedor sem valor
        services.Configure<OpenIdKeyStorageOptions>(storage => storage.Informed = true);
        return;

      default:
        // Fora de contêiner, sem valor, não há o que conferir
        if (!runningInContainer)
        {
          return;
        }

        services.Configure<OpenIdKeyStorageOptions>(storage => storage.WarnBy.Add(name));
        break;
    }

    services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<KeyManagementOptions>, OpenIdKeyStorageValidator>());
    services.AddOptions<KeyManagementOptions>().ValidateOnStart();
  }

  #endregion
}
