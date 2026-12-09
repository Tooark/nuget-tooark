using Tooark.Exceptions;

namespace Tooark.Enums;

/// <summary>
/// Provedores de Cloud.
/// </summary>
public sealed class ECloudProvider
{
  #region Cloud Providers

  /// <summary>
  /// Nenhum provedor de Cloud.
  /// </summary>
  public static readonly ECloudProvider None = new(0, "None");

  /// <summary>
  /// Amazon Web Services.
  /// </summary>
  public static readonly ECloudProvider Amazon = new(1, "AWS");

  /// <summary>
  /// Google Cloud Platform.
  /// </summary>
  public static readonly ECloudProvider Google = new(2, "GCP");

  /// <summary>
  /// Microsoft Azure.
  /// </summary>
  public static readonly ECloudProvider Microsoft = new(3, "Azure");

  #endregion

  #region Constructor

  /// <summary>
  /// Construtor privado da classe.
  /// </summary>
  /// <param name="id">Identificador do provedor de Cloud.</param>
  /// <param name="description">Descrição do provedor de Cloud.</param>
  /// <returns>Uma instância da classe <see cref="ECloudProvider"/>.</returns>
  private ECloudProvider(int id, string description)
  {
    Id = id;
    Description = description;
  }

  #endregion

  #region Private Properties

  /// <summary>
  /// Id do provedor de Cloud.
  /// </summary>
  private int Id { get; }

  /// <summary>
  /// Descrição do provedor de Cloud.
  /// </summary>
  private string Description { get; }

  #endregion

  #region Private Methods

  /// <summary>
  /// Função que procura um provedor de Cloud pela descrição.
  /// </summary>
  /// <remarks>
  /// A caixa e os espaços das extremidades são normalizados, então "aws", "AWS" e " Aws " são o mesmo
  /// provedor. Aceita também o nome da empresa: "Amazon", "Google" e "Microsoft".
  /// </remarks>
  /// <param name="description">Descrição do provedor de Cloud.</param>
  /// <returns>O provedor de Cloud, inclusive <see cref="None"/>, ou nulo quando a descrição não corresponde a nenhum.</returns>
  private static ECloudProvider? FindByDescription(string? description) => description?.Trim().ToUpperInvariant() switch
  {
    "NONE" => None,
    "AMAZON" => Amazon,
    "AWS" => Amazon,
    "GOOGLE" => Google,
    "GCP" => Google,
    "MICROSOFT" => Microsoft,
    "AZURE" => Microsoft,
    _ => null
  };

  /// <summary>
  /// Função que procura um provedor de Cloud pelo id.
  /// </summary>
  /// <param name="id">Id do provedor de Cloud.</param>
  /// <returns>O provedor de Cloud, inclusive <see cref="None"/>, ou nulo quando o id não corresponde a nenhum.</returns>
  private static ECloudProvider? FindById(int id) => id switch
  {
    0 => None,
    1 => Amazon,
    2 => Google,
    3 => Microsoft,
    _ => null
  };

  /// <summary>
  /// Função que retorna um provedor de Cloud a partir de sua descrição.
  /// </summary>
  /// <remarks>
  /// A caixa e os espaços das extremidades são normalizados, então "aws", "AWS" e " Aws " são o mesmo
  /// provedor. Descrição desconhecida resulta em <see cref="None"/>.
  /// </remarks>
  /// <param name="description">Descrição do provedor de Cloud.</param>
  /// <returns>Uma instância de <see cref="ECloudProvider"/>.</returns>
  private static ECloudProvider FromDescription(string description) => FindByDescription(description) ?? None;

  /// <summary>
  /// Função que retorna um provedor de Cloud a partir de seu id.
  /// </summary>
  /// <param name="id">Id do provedor de Cloud.</param>
  /// <returns>Uma instância de <see cref="ECloudProvider"/>.</returns>
  private static ECloudProvider FromId(int id) => FindById(id) ?? None;

  #endregion

  #region Methods, Overrides and Implicit Operators

  /// <summary>
  /// Tenta obter um provedor de Cloud a partir de sua descrição.
  /// </summary>
  /// <remarks>
  /// A caixa e os espaços das extremidades são normalizados e os nomes das empresas são aceitos, como na conversão
  /// implícita de <see cref="string"/>. Diferente dela, separa o <see cref="None"/> pedido (descrição <c>None</c>) de
  /// uma descrição desconhecida.
  /// </remarks>
  /// <param name="description">Descrição do provedor de Cloud.</param>
  /// <param name="provider">
  /// O provedor de Cloud encontrado, ou <see cref="None"/> quando a descrição é nula, vazia ou desconhecida.
  /// </param>
  /// <returns>Verdadeiro quando a descrição corresponde a um provedor de Cloud, inclusive <c>None</c>.</returns>
  public static bool TryParse(string? description, out ECloudProvider provider)
  {
    var found = FindByDescription(description);

    provider = found ?? None;

    return found is not null;
  }

  /// <summary>
  /// Tenta obter um provedor de Cloud a partir de seu id.
  /// </summary>
  /// <remarks>
  /// Diferente da conversão implícita de <see cref="int"/>, separa o <see cref="None"/> pedido (id 0) de um id
  /// desconhecido.
  /// </remarks>
  /// <param name="id">Id do provedor de Cloud.</param>
  /// <param name="provider">O provedor de Cloud encontrado, ou <see cref="None"/> quando o id é desconhecido.</param>
  /// <returns>Verdadeiro quando o id corresponde a um provedor de Cloud, inclusive 0 (<c>None</c>).</returns>
  public static bool TryParse(int id, out ECloudProvider provider)
  {
    var found = FindById(id);

    provider = found ?? None;

    return found is not null;
  }

  /// <summary>
  /// Sobrescrita do método <see cref="object.ToString"/> para retornar a descrição do provedor de Cloud.
  /// </summary>
  /// <returns>A descrição do provedor de Cloud.</returns>
  public override string ToString() => Description;

  /// <summary>
  /// Método que retorna o id do provedor de Cloud.
  /// </summary>
  /// <returns>O id do provedor de Cloud.</returns>
  public int ToInt() => Id;

  /// <summary>
  /// Conversão implícita de <see cref="ECloudProvider"/> para <see cref="int"/>.
  /// </summary>
  /// <param name="provider">Instância de <see cref="ECloudProvider"/>.</param>
  /// <returns>Id do provedor de Cloud.</returns>
  /// <exception cref="InternalServerErrorException">Lançada quando a instância é nula.</exception>
  public static implicit operator int(ECloudProvider provider) =>
    provider?.Id ?? throw new InternalServerErrorException("Invalid.Parameter;null");

  /// <summary>
  /// Conversão implícita de <see cref="ECloudProvider"/> para <see cref="string"/>.
  /// </summary>
  /// <param name="provider">Instância de <see cref="ECloudProvider"/>.</param>
  /// <returns>Descrição do provedor de Cloud.</returns>
  /// <exception cref="InternalServerErrorException">Lançada quando a instância é nula.</exception>
  public static implicit operator string(ECloudProvider provider) =>
    provider?.Description ?? throw new InternalServerErrorException("Invalid.Parameter;null");

  /// <summary>
  /// Conversão implícita de <see cref="int"/> para <see cref="ECloudProvider"/>.
  /// </summary>
  /// <param name="id">Id do provedor de Cloud.</param>
  /// <returns>Uma instância de <see cref="ECloudProvider"/>.</returns>
  public static implicit operator ECloudProvider(int id) => FromId(id);

  /// <summary>
  /// Conversão implícita de <see cref="string"/> para <see cref="ECloudProvider"/>.
  /// </summary>
  /// <param name="description">Descrição do provedor de Cloud.</param>
  /// <returns>Uma instância de <see cref="ECloudProvider"/>.</returns>
  public static implicit operator ECloudProvider(string description) => FromDescription(description);

  #endregion
}
