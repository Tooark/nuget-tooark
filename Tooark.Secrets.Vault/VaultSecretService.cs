using Microsoft.Extensions.Options;
using Tooark.Exceptions;
using Tooark.Secrets.Vault.Internal;
using Tooark.Secrets.Vault.Options;

namespace Tooark.Secrets.Vault;

/// <summary>
/// Serviço que lê segredos do KV v2 do HashiCorp Vault ou do OpenBao em tempo de execução, com cache.
/// </summary>
/// <remarks>
/// O nome é o caminho do segredo no KV, como <c>arkuest/prod/tenants/acme</c>. O valor é o objeto JSON com os campos
/// do segredo; <see cref="SecretServiceBase.GetFieldAsync"/> lê um campo dele.
/// </remarks>
public sealed class VaultSecretService : SecretServiceBase, IDisposable
{
  #region Private Fields

  /// <summary>
  /// O cliente do cofre.
  /// </summary>
  private readonly VaultClient _client;

  #endregion

  #region Constructors

  /// <summary>
  /// Cria o serviço a partir das opções.
  /// </summary>
  /// <remarks>
  /// As opções são validadas aqui, como no início da aplicação: sem endereço, ou com o método de autenticação
  /// incompleto, a criação falha com a chave de mensagem da opção. As variáveis <c>VAULT_*</c> e <c>BAO_*</c> só entram pelo
  /// registro e pela fonte de configuração; aqui valem as opções como vieram.
  /// </remarks>
  /// <param name="options">As opções dos segredos no Vault.</param>
  /// <param name="timeProvider">O relógio do cache. Opcional.</param>
  /// <exception cref="ArgumentNullException">Quando as opções são nulas.</exception>
  /// <exception cref="InternalServerErrorException">Quando as opções são inválidas.</exception>
  public VaultSecretService(IOptions<VaultSecretsOptions> options, TimeProvider? timeProvider = null)
    : this(new VaultClient(Validated(options)), options, timeProvider)
  {
  }

  /// <summary>
  /// Cria o serviço a partir das opções, com as chamadas ao cofre passando pelo handler HTTP informado.
  /// </summary>
  /// <remarks>
  /// Serve para o que o handler padrão não cobre, como uma CA privada, um proxy ou um certificado de cliente (mTLS). O
  /// handler continua de quem chamou: não é descartado com o serviço, e o tempo de vida das conexões é o dele. As
  /// opções são validadas como no outro construtor. O registro do pacote não usa este construtor.
  /// </remarks>
  /// <param name="handler">O handler HTTP das chamadas ao cofre.</param>
  /// <param name="options">As opções dos segredos no Vault.</param>
  /// <param name="timeProvider">O relógio do cache. Opcional.</param>
  /// <exception cref="ArgumentNullException">Quando o handler ou as opções são nulos.</exception>
  /// <exception cref="InternalServerErrorException">Quando as opções são inválidas.</exception>
  public VaultSecretService(HttpMessageHandler handler, IOptions<VaultSecretsOptions> options, TimeProvider? timeProvider = null)
    : this(new VaultClient(Validated(options), handler ?? throw new ArgumentNullException(nameof(handler))), options, timeProvider)
  {
  }

  /// <summary>
  /// Cria o serviço sobre o cliente informado.
  /// </summary>
  /// <param name="client">O cliente do cofre.</param>
  /// <param name="options">As opções dos segredos no Vault.</param>
  /// <param name="timeProvider">O relógio do cache. Opcional.</param>
  internal VaultSecretService(VaultClient client, IOptions<VaultSecretsOptions> options, TimeProvider? timeProvider = null)
    : base(options.Value, timeProvider)
  {
    _client = client;
  }

  #endregion

  #region Methods

  /// <inheritdoc/>
  public void Dispose() => _client.Dispose();

  #endregion

  #region Protected Methods

  /// <inheritdoc/>
  /// <exception cref="BadRequestException">Quando o nome tem um trecho <c>.</c> ou <c>..</c>.</exception>
  protected override async Task<string?> ReadAsync(string name, CancellationToken cancellationToken)
  {
    // O endereço da chamada resolve "." e "..": um nome montado com um valor de fora sairia do caminho que a aplicação
    // fixou, e até do Mount. A mensagem vai sem o nome, porque o erro 400 pode chegar a quem mandou o valor
    if (name.Split('/').Any(segment => segment is "." or ".."))
    {
      throw new BadRequestException("Secrets.NameInvalid");
    }

    return (await _client.ReadAsync(name.Trim('/'), cancellationToken).ConfigureAwait(false))?.GetRawText();
  }

  #endregion

  #region Private Methods

  /// <summary>
  /// Valida as opções antes de o cliente usá-las.
  /// </summary>
  /// <param name="options">As opções dos segredos no Vault.</param>
  /// <returns>As opções validadas.</returns>
  /// <exception cref="ArgumentNullException">Quando as opções são nulas.</exception>
  /// <exception cref="InternalServerErrorException">Quando as opções são inválidas.</exception>
  private static VaultSecretsOptions Validated(IOptions<VaultSecretsOptions> options)
  {
    ArgumentNullException.ThrowIfNull(options);
    options.Value.Validate();

    return options.Value;
  }

  #endregion
}
