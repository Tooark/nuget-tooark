using Tooark.Exceptions;
using Tooark.Secrets.Options;

namespace Tooark.Secrets.Vault.Options;

/// <summary>
/// Classe que representa as opções dos segredos no HashiCorp Vault ou no OpenBao.
/// </summary>
/// <remarks>
/// Lidas da seção <c>Secrets</c>, junto com as opções comuns. O OpenBao mantém a API do Vault, então as mesmas
/// opções servem aos dois. Endereço, token e namespace ausentes na configuração e no ajuste por código são lidos das
/// variáveis de ambiente do cliente de linha de comando: primeiro <c>VAULT_ADDR</c>, <c>VAULT_TOKEN</c> e
/// <c>VAULT_NAMESPACE</c>, depois <c>BAO_ADDR</c>, <c>BAO_TOKEN</c> e <c>BAO_NAMESPACE</c>. Um valor informado vale
/// por cima delas.
/// </remarks>
public class VaultSecretsOptions : SecretsOptions
{
  #region Constants

  /// <summary>
  /// Métodos de autenticação aceitos.
  /// </summary>
  private static readonly IReadOnlySet<string> AuthMethods =
    new HashSet<string>(["Token", "AppRole", "Kubernetes"], StringComparer.OrdinalIgnoreCase);

  #endregion

  #region Properties

  /// <summary>
  /// Endereço do cofre, como <c>https://vault.empresa.com:8200</c>. Obrigatório.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Sem valor, vem da variável <c>VAULT_ADDR</c> e, sem ela, da <c>BAO_ADDR</c>. Ausente nos três lugares, a
  /// aplicação não sobe, com <c>Options.Secrets.Vault.AddressNotConfigured</c>; um valor que não é uma URL
  /// <c>http</c> ou <c>https</c> absoluta também impede, com <c>Options.Secrets.Vault.AddressInvalid;{valor}</c>.
  /// </para>
  /// <para>
  /// Um caminho no endereço é mantido: com <c>https://proxy.empresa.com/vault</c>, as chamadas vão para
  /// <c>https://proxy.empresa.com/vault/v1/...</c>.
  /// </para>
  /// </remarks>
  public string? Address { get; set; }

  /// <summary>
  /// Namespace do cofre, no Vault Enterprise ou no OpenBao. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// Com valor, vai no cabeçalho <c>X-Vault-Namespace</c> de todas as chamadas, inclusive a do login: o KV e o método
  /// de autenticação são procurados dentro desse namespace. Sem valor, vem da variável <c>VAULT_NAMESPACE</c> e, sem
  /// ela, da <c>BAO_NAMESPACE</c>; sem nenhum, as chamadas vão sem namespace.
  /// </remarks>
  public string? Namespace { get; set; }

  /// <summary>
  /// Caminho de montagem do segredo KV versão 2. Padrão: <c>secret</c>.
  /// </summary>
  /// <remarks>
  /// As leituras vão para <c>/v1/{Mount}/data/{caminho}</c> e as listagens para <c>/v1/{Mount}/metadata/{caminho}</c>,
  /// na fonte de configuração e no <c>ISecretService</c>. Só o KV versão 2 é suportado. Mude quando o KV foi
  /// habilitado em outro caminho, como <c>kv</c> ou <c>apps</c>. Barras nas pontas são ignoradas (<c>/kv/</c> vale
  /// <c>kv</c>); um valor vazio, só com barras, com um trecho em branco ou com <c>.</c> e <c>..</c> impede a
  /// aplicação de subir, com <c>Options.Secrets.Vault.MountInvalid;{valor}</c>.
  /// </remarks>
  public string Mount { get; set; } = "secret";

  /// <summary>
  /// Caminho no KV carregado na configuração, como <c>arkuest/prod</c>. Padrão: nenhum. Obrigatório para a fonte de
  /// configuração.
  /// </summary>
  /// <remarks>
  /// <para>
  /// O caminho é percorrido recursivamente, até 10 níveis abaixo dele, e cada campo de um segredo vira uma chave: o
  /// campo <c>SecretKey</c> do segredo <c>arkuest/prod/Storage</c> vira <c>Storage:SecretKey</c>, e os campos do
  /// segredo no próprio caminho ficam na raiz (o campo <c>Jwt__Secret</c> do segredo <c>arkuest/prod</c> vira
  /// <c>Jwt:Secret</c>). Vale a versão atual de cada segredo; um segredo cuja versão atual foi excluída fica de fora.
  /// </para>
  /// <para>
  /// Sem valor, o <c>AddTooarkSecretsVault</c> do <c>IConfigurationBuilder</c> impede a aplicação de subir, com
  /// <c>Options.Secrets.SourceNotConfigured</c>. O <c>ISecretService</c> não usa o caminho: lê qualquer caminho do KV.
  /// </para>
  /// </remarks>
  public string? Path { get; set; }

  /// <summary>
  /// Como a aplicação se autentica no cofre: <c>Token</c>, <c>AppRole</c> ou <c>Kubernetes</c>. Padrão: <c>Token</c>.
  /// </summary>
  /// <remarks>
  /// <list type="bullet">
  ///   <item><description><c>Token</c>: o <see cref="Token"/> vai direto em cada chamada, sem login, e não é renovado: quando ele expira ou é revogado, as leituras passam a falhar com <c>Secrets.AccessDenied</c>. Para desenvolvimento e testes.</description></item>
  ///   <item><description><c>AppRole</c>: login com <see cref="RoleId"/> e <see cref="SecretId"/> no primeiro uso. Quando o cofre recusa o token recebido, por ter expirado ou sido revogado, é feito um novo login e a chamada é repetida uma vez. Para máquinas, VMs e pipelines.</description></item>
  ///   <item><description><c>Kubernetes</c>: login com <see cref="Role"/> e o token da conta de serviço do pod, lido de <see cref="KubernetesTokenPath"/>, com a mesma renovação do <c>AppRole</c>. Para aplicações num cluster Kubernetes.</description></item>
  /// </list>
  /// <para>
  /// O nome é comparado sem diferenciar maiúsculas de minúsculas. Outro valor impede a aplicação de subir, com
  /// <c>Options.Secrets.Vault.AuthMethodInvalid;{valor}</c>, e cada método exige as próprias credenciais no registro.
  /// A fonte de configuração e o <c>ISecretService</c> fazem cada um o próprio login.
  /// </para>
  /// </remarks>
  public string AuthMethod { get; set; } = "Token";

  /// <summary>
  /// Caminho de montagem do método de autenticação. Padrão: <c>approle</c> no método <c>AppRole</c> e
  /// <c>kubernetes</c> no método <c>Kubernetes</c>.
  /// </summary>
  /// <remarks>
  /// O login vai para <c>/v1/auth/{AuthMount}/login</c>. Informe quando o método foi habilitado em outro caminho,
  /// como um caminho por cluster Kubernetes. Não é usado no método <c>Token</c>, mas é conferido em qualquer método:
  /// segue a mesma regra de <see cref="Mount"/>, e um valor inválido impede a aplicação de subir, com
  /// <c>Options.Secrets.Vault.AuthMountInvalid;{valor}</c>.
  /// </remarks>
  public string? AuthMount { get; set; }

  /// <summary>
  /// Token de acesso, no método <c>Token</c>. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// Sem valor, vem da variável <c>VAULT_TOKEN</c> e, sem ela, da <c>BAO_TOKEN</c>. Obrigatório no método
  /// <c>Token</c>: ausente nos três lugares, a aplicação não sobe, com <c>Options.Secrets.Vault.TokenNotConfigured</c>.
  /// Ignorado nos outros métodos. Não é renovado. Entregue pelo ambiente, e nunca pelo <c>appsettings.json</c>
  /// versionado.
  /// </remarks>
  public string? Token { get; set; }

  /// <summary>
  /// Role ID, no método <c>AppRole</c>. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// Obrigatório no método <c>AppRole</c>, junto com <see cref="SecretId"/>: sem um dos dois, a aplicação não sobe,
  /// com <c>Options.Secrets.Vault.AppRoleNotConfigured</c>. Ignorado nos outros métodos.
  /// </remarks>
  public string? RoleId { get; set; }

  /// <summary>
  /// Secret ID, no método <c>AppRole</c>. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Obrigatório no método <c>AppRole</c>, junto com <see cref="RoleId"/>: sem um dos dois, a aplicação não sobe, com
  /// <c>Options.Secrets.Vault.AppRoleNotConfigured</c>. É a credencial do login: entregue pelo ambiente, e nunca pelo
  /// <c>appsettings.json</c> versionado.
  /// </para>
  /// <para>
  /// O mesmo Secret ID é usado em cada login, inclusive nos novos logins depois que o token expira, e a fonte de
  /// configuração e o <c>ISecretService</c> fazem um login cada. Um Secret ID de uso único ou de validade curta faz um
  /// desses logins falhar, com <c>Secrets.Vault.LoginFailed</c>.
  /// </para>
  /// </remarks>
  public string? SecretId { get; set; }

  /// <summary>
  /// Role do cofre, no método <c>Kubernetes</c>. Padrão: nenhuma.
  /// </summary>
  /// <remarks>
  /// É a role criada no método <c>kubernetes</c> do cofre, que liga a conta de serviço do pod às políticas.
  /// Obrigatória no método <c>Kubernetes</c>: sem ela, a aplicação não sobe, com
  /// <c>Options.Secrets.Vault.KubernetesRoleNotConfigured</c>. Ignorada nos outros métodos.
  /// </remarks>
  public string? Role { get; set; }

  /// <summary>
  /// Arquivo com o token da conta de serviço do pod, enviado no login do método <c>Kubernetes</c>. Padrão:
  /// <c>/var/run/secrets/kubernetes.io/serviceaccount/token</c>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// O arquivo é lido a cada login, então um token que o Kubernetes renova no arquivo vale no login seguinte. Mude
  /// quando o token é projetado em outro caminho, como um token com audiência própria para o cofre.
  /// </para>
  /// <para>
  /// A existência do arquivo não é conferida no registro: sem ele, o login falha com
  /// <c>Secrets.Vault.KubernetesTokenNotFound;{caminho}</c>, na carga da configuração (veja
  /// <see cref="SecretsOptions.Optional"/>) ou na primeira leitura do <c>ISecretService</c>. Ignorado nos outros
  /// métodos.
  /// </para>
  /// </remarks>
  public string KubernetesTokenPath { get; set; } = "/var/run/secrets/kubernetes.io/serviceaccount/token";

  /// <summary>
  /// Tempo máximo, em segundos, de cada chamada HTTP ao cofre. Padrão: 100, o mesmo do <c>HttpClient</c> do .NET.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Vale para cada login, leitura e listagem, na fonte de configuração e no <c>ISecretService</c>, com o handler
  /// padrão ou com um handler da aplicação. Passado o prazo sem resposta, a chamada falha com
  /// <c>Secrets.OperationFailed</c>, com o <see cref="TaskCanceledException"/> na <c>InnerException</c>. Uma chamada
  /// recusada por token expirado é repetida depois de um novo login, e cada chamada tem o próprio prazo.
  /// </para>
  /// <para>
  /// No <c>ISecretService</c>, é o prazo de cada chamada além do <c>CancellationToken</c> de quem chama: diminua para
  /// uma leitura desistir antes quando o cofre não responde. Na fonte de configuração, a carga inteira também para em
  /// <see cref="SecretsOptions.TimeoutSeconds"/> (30 por padrão), e vale o prazo que acabar primeiro.
  /// </para>
  /// <para>
  /// Aceita de 1 a <see cref="SecretsOptions.MaximumTimeoutSeconds"/> segundos (300); fora disso a aplicação não sobe,
  /// com <c>Options.Secrets.Vault.RequestTimeoutInvalid;1;300</c>.
  /// </para>
  /// </remarks>
  public int RequestTimeoutSeconds { get; set; } = 100;

  #endregion

  #region Validate

  /// <summary>
  /// Valida as opções.
  /// </summary>
  /// <exception cref="InternalServerErrorException">
  /// Quando o endereço está ausente ou é inválido, o caminho de montagem é inválido, o método de autenticação não
  /// existe, faltam as credenciais dele ou o tempo de cada chamada está fora da faixa.
  /// </exception>
  public override void Validate()
  {
    base.Validate();

    if (string.IsNullOrWhiteSpace(Address))
    {
      throw new InternalServerErrorException("Options.Secrets.Vault.AddressNotConfigured");
    }

    if (!(Uri.TryCreate(Address, UriKind.Absolute, out var url) && (url.Scheme == Uri.UriSchemeHttps || url.Scheme == Uri.UriSchemeHttp)))
    {
      throw new InternalServerErrorException($"Options.Secrets.Vault.AddressInvalid;{Address}");
    }

    // Um caminho vazio montaria /v1//data/...; ".." levaria a chamada para outro caminho do Vault
    if (!IsValidMount(Mount))
    {
      throw new InternalServerErrorException($"Options.Secrets.Vault.MountInvalid;{Mount}");
    }

    if (AuthMount is not null && !IsValidMount(AuthMount))
    {
      throw new InternalServerErrorException($"Options.Secrets.Vault.AuthMountInvalid;{AuthMount}");
    }

    if (!AuthMethods.Contains(AuthMethod ?? string.Empty))
    {
      throw new InternalServerErrorException($"Options.Secrets.Vault.AuthMethodInvalid;{AuthMethod}");
    }

    if (IsMethod("Token") && string.IsNullOrWhiteSpace(Token))
    {
      throw new InternalServerErrorException("Options.Secrets.Vault.TokenNotConfigured");
    }

    if (IsMethod("AppRole") && (string.IsNullOrWhiteSpace(RoleId) || string.IsNullOrWhiteSpace(SecretId)))
    {
      throw new InternalServerErrorException("Options.Secrets.Vault.AppRoleNotConfigured");
    }

    if (IsMethod("Kubernetes") && string.IsNullOrWhiteSpace(Role))
    {
      throw new InternalServerErrorException("Options.Secrets.Vault.KubernetesRoleNotConfigured");
    }

    OptionsGuard.Range("Options.Secrets.Vault.RequestTimeoutInvalid", RequestTimeoutSeconds, 1, MaximumTimeoutSeconds);
  }

  #endregion

  #region Internal Methods

  /// <summary>
  /// Indica se o método de autenticação configurado é o informado.
  /// </summary>
  /// <param name="method">O método.</param>
  /// <returns>Verdadeiro quando é o método configurado.</returns>
  internal bool IsMethod(string method) => string.Equals(AuthMethod, method, StringComparison.OrdinalIgnoreCase);

  /// <summary>
  /// Completa endereço, token e namespace ausentes com as variáveis de ambiente do Vault ou do OpenBao.
  /// </summary>
  /// <param name="environment">Lê uma variável de ambiente.</param>
  internal void ApplyEnvironment(Func<string, string?> environment)
  {
    Address = FirstFilled(Address, environment("VAULT_ADDR"), environment("BAO_ADDR"));
    Token = FirstFilled(Token, environment("VAULT_TOKEN"), environment("BAO_TOKEN"));
    Namespace = FirstFilled(Namespace, environment("VAULT_NAMESPACE"), environment("BAO_NAMESPACE"));
  }

  #endregion

  #region Private Methods

  /// <summary>
  /// Devolve o primeiro valor preenchido.
  /// </summary>
  /// <param name="values">Os valores, em ordem de preferência.</param>
  /// <returns>O primeiro valor preenchido, ou nulo.</returns>
  private static string? FirstFilled(params string?[] values) => values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

  /// <summary>
  /// Indica se o caminho de montagem forma um caminho válido na API do Vault.
  /// </summary>
  /// <param name="mount">O caminho informado.</param>
  /// <returns>Verdadeiro com ao menos um trecho e nenhum trecho em branco, <c>.</c> ou <c>..</c>.</returns>
  private static bool IsValidMount(string? mount)
  {
    var segments = (mount ?? string.Empty).Split('/', StringSplitOptions.RemoveEmptyEntries);

    return segments.Length > 0 && segments.All(segment => !string.IsNullOrWhiteSpace(segment) && segment != "." && segment != "..");
  }

  #endregion
}
