using Tooark.Exceptions;

namespace Tooark.Enums;

/// <summary>
/// Tipos de arquivo.
/// </summary>
public sealed class EFileType
{
  #region File Types

  /// <summary>
  /// Tipo de arquivo desconhecido. Seu id é 0 e sua descrição é "Unknown".
  /// </summary>
  public static readonly EFileType Unknown = new(0, "Unknown");

  /// <summary>
  /// Tipo de arquivo documento. Seu id é 1 e sua descrição é "Document".
  /// </summary>
  public static readonly EFileType Document = new(1, "Document");

  /// <summary>
  /// Tipo de arquivo imagem. Seu id é 2 e sua descrição é "Image".
  /// </summary>
  public static readonly EFileType Image = new(2, "Image");

  /// <summary>
  /// Tipo de arquivo vídeo. Seu id é 3 e sua descrição é "Video".
  /// </summary>
  public static readonly EFileType Video = new(3, "Video");

  /// <summary>
  /// Tipo de arquivo áudio. Seu id é 4 e sua descrição é "Audio".
  /// </summary>
  public static readonly EFileType Audio = new(4, "Audio");

  #endregion

  #region Constructor

  /// <summary>
  /// Construtor privado da classe.
  /// </summary>
  /// <param name="id">Id do tipo.</param>
  /// <param name="description">Descrição do tipo.</param>
  /// <returns>Uma nova instância de <see cref="EFileType"/>.</returns>
  private EFileType(int id, string description)
  {
    Id = id;
    Description = description;
  }

  #endregion

  #region Private Properties

  /// <summary>
  /// Id do tipo.
  /// </summary>
  private int Id { get; }

  /// <summary>
  /// Descrição do tipo.
  /// </summary>
  private string Description { get; }

  #endregion

  #region Private Methods

  /// <summary>
  /// Função que procura um tipo pela descrição.
  /// </summary>
  /// <remarks>
  /// A caixa e os espaços das extremidades são normalizados.
  /// </remarks>
  /// <param name="description">Descrição do tipo.</param>
  /// <returns>O tipo, inclusive <see cref="Unknown"/>, ou nulo quando a descrição não corresponde a nenhum.</returns>
  private static EFileType? FindByDescription(string? description) => description?.Trim().ToLowerInvariant() switch
  {
    "unknown" => Unknown,
    "document" => Document,
    "image" => Image,
    "video" => Video,
    "audio" => Audio,
    _ => null
  };

  /// <summary>
  /// Função que procura um tipo pelo id.
  /// </summary>
  /// <param name="id">Id do tipo.</param>
  /// <returns>O tipo, inclusive <see cref="Unknown"/>, ou nulo quando o id não corresponde a nenhum.</returns>
  private static EFileType? FindById(int id) => id switch
  {
    0 => Unknown,
    1 => Document,
    2 => Image,
    3 => Video,
    4 => Audio,
    _ => null
  };

  /// <summary>
  /// Função que retorna um tipo a partir de sua descrição.
  /// </summary>
  /// <remarks>
  /// A caixa e os espaços das extremidades são normalizados. Descrição desconhecida resulta em
  /// <see cref="Unknown"/>, que é o membro previsto para valores não reconhecidos.
  /// </remarks>
  /// <param name="description">Descrição do tipo.</param>
  /// <returns>Uma instância de <see cref="EFileType"/>.</returns>
  private static EFileType FromDescription(string description) => FindByDescription(description) ?? Unknown;

  /// <summary>
  /// Função que retorna um tipo a partir de seu id.
  /// </summary>
  /// <param name="id">Id do tipo.</param>
  /// <returns>Uma instância de <see cref="EFileType"/>.</returns>
  private static EFileType FromId(int id) => FindById(id) ?? Unknown;

  #endregion

  #region Methods, Overrides and Implicit Operators

  /// <summary>
  /// Tenta obter um tipo a partir de sua descrição.
  /// </summary>
  /// <remarks>
  /// A caixa e os espaços das extremidades são normalizados, como na conversão implícita de <see cref="string"/>.
  /// Diferente dela, separa o <see cref="Unknown"/> pedido (descrição <c>Unknown</c>) de uma descrição desconhecida.
  /// </remarks>
  /// <param name="description">Descrição do tipo.</param>
  /// <param name="fileType">O tipo encontrado, ou <see cref="Unknown"/> quando a descrição é nula, vazia ou desconhecida.</param>
  /// <returns>Verdadeiro quando a descrição corresponde a um tipo, inclusive <c>Unknown</c>.</returns>
  public static bool TryParse(string? description, out EFileType fileType)
  {
    var found = FindByDescription(description);

    fileType = found ?? Unknown;

    return found is not null;
  }

  /// <summary>
  /// Tenta obter um tipo a partir de seu id.
  /// </summary>
  /// <remarks>
  /// Diferente da conversão implícita de <see cref="int"/>, separa o <see cref="Unknown"/> pedido (id 0) de um id
  /// desconhecido.
  /// </remarks>
  /// <param name="id">Id do tipo.</param>
  /// <param name="fileType">O tipo encontrado, ou <see cref="Unknown"/> quando o id é desconhecido.</param>
  /// <returns>Verdadeiro quando o id corresponde a um tipo, inclusive 0 (<c>Unknown</c>).</returns>
  public static bool TryParse(int id, out EFileType fileType)
  {
    var found = FindById(id);

    fileType = found ?? Unknown;

    return found is not null;
  }

  /// <summary>
  /// Sobrescrita do método <see cref="object.ToString"/> para retornar a descrição do tipo.
  /// </summary>
  /// <returns>A descrição do tipo.</returns>
  public override string ToString() => Description;

  /// <summary>
  /// Método que retorna o id do tipo.
  /// </summary>
  /// <returns>O id do tipo.</returns>
  public int ToInt() => Id;

  /// <summary>
  /// Conversão implícita de <see cref="EFileType"/> para <see cref="int"/>.
  /// </summary>
  /// <param name="fileType">Instância de <see cref="EFileType"/>.</param>
  /// <returns>Id do tipo.</returns>
  /// <exception cref="InternalServerErrorException">Lançada quando a instância é nula.</exception>
  public static implicit operator int(EFileType fileType) =>
    fileType?.Id ?? throw new InternalServerErrorException("Invalid.Parameter;null");

  /// <summary>
  /// Conversão implícita de <see cref="EFileType"/> para <see cref="string"/>.
  /// </summary>
  /// <param name="fileType">Instância de <see cref="EFileType"/>.</param>
  /// <returns>Descrição do tipo.</returns>
  /// <exception cref="InternalServerErrorException">Lançada quando a instância é nula.</exception>
  public static implicit operator string(EFileType fileType) =>
    fileType?.Description ?? throw new InternalServerErrorException("Invalid.Parameter;null");

  /// <summary>
  /// Conversão implícita de <see cref="int"/> para <see cref="EFileType"/>.
  /// </summary>
  /// <param name="id">Id do tipo.</param>
  /// <returns>Uma instância de <see cref="EFileType"/>.</returns>
  public static implicit operator EFileType(int id) => FromId(id);

  /// <summary>
  /// Conversão implícita de <see cref="string"/> para <see cref="EFileType"/>.
  /// </summary>
  /// <param name="description">Descrição do tipo.</param>
  /// <returns>Uma instância de <see cref="EFileType"/>.</returns>
  public static implicit operator EFileType(string description) => FromDescription(description);

  #endregion
}
