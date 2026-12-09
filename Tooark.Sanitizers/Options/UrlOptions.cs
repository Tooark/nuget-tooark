using Tooark.Exceptions;
using Tooark.Sanitizers.Internal;

namespace Tooark.Sanitizers.Options;

/// <summary>
/// Opções do sanitizador de URL (<c>IUrlSanitizerService</c>), lidas de <c>Sanitizers:Url</c>.
/// </summary>
/// <remarks>
/// Não valem para os atributos de URL do HTML, que seguem <see cref="HtmlOptions.AllowedSchemes"/>, nem para as URLs
/// do conteúdo do <c>@tooark/wysiwyg</c>, que seguem a regra fixa do componente.
/// </remarks>
public class UrlOptions
{
  #region Constants

  /// <summary>
  /// Esquemas permitidos quando a configuração não informa nenhum.
  /// </summary>
  internal static readonly string[] DefaultSchemes = ["http", "https"];

  #endregion

  #region Properties

  /// <summary>
  /// Esquemas aceitos em uma URL absoluta, como <c>https</c> e <c>mailto</c>. Padrão: <c>http</c> e <c>https</c>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Uma URL absoluta com outro esquema é recusada: <c>Sanitize</c> devolve texto vazio e <c>IsSafe</c>, false. Com
  /// o padrão, <c>mailto:</c> e <c>tel:</c> são recusados. A lista informada substitui <c>http</c> e <c>https</c>:
  /// com <c>["https", "mailto"]</c>, <c>http://exemplo.com</c> passa a ser recusada. Nula, valem <c>http</c> e
  /// <c>https</c>; a lista do <c>appsettings.json</c> não se soma a elas.
  /// </para>
  /// <para>
  /// Com <c>[]</c>, nenhum esquema é aceito: toda URL absoluta é recusada, e só passam as relativas, com
  /// <see cref="AllowRelative"/>. No <c>appsettings.json</c>, <c>[]</c>, <c>""</c> e uma variável de ambiente vazia
  /// também chegam como lista vazia; para ficar com o padrão, omita a chave. Numa fonte que sobrepõe outra, o
  /// <c>[]</c> e o valor vazio não apagam os itens da fonte de baixo, e as listas se juntam por posição. Um item em
  /// branco impede a aplicação de subir, com <c>Options.Sanitizers.Url.ItemEmpty;AllowedSchemes</c>.
  /// </para>
  /// <para>
  /// O esquema é aceito com ou sem os dois-pontos e sem diferenciar maiúsculas. <c>javascript</c>, <c>vbscript</c>
  /// e <c>data</c> não podem ser liberados e impedem a aplicação de subir, com
  /// <c>Options.Sanitizers.SchemeNotAllowed;{esquema}</c>; um esquema com sintaxe inválida também, com
  /// <c>Options.Sanitizers.SchemeInvalid;{valor}</c>.
  /// </para>
  /// </remarks>
  public string[]? AllowedSchemes { get; set; }

  /// <summary>
  /// Aceita URLs relativas. Padrão: false.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com false, só URLs absolutas com um esquema de <see cref="AllowedSchemes"/> passam. Com true, passam também as
  /// que começam com <c>/</c>, <c>#</c>, <c>?</c>, <c>./</c> ou <c>../</c>, como estão, a mesma regra do
  /// <c>@tooark/wysiwyg</c>. Um caminho sem prefixo, como <c>uploads/x.png</c>, continua recusado.
  /// </para>
  /// <para>
  /// Uma URL que começa com <c>//</c> ou <c>/\</c> (<c>//outro-site.com/x</c>) também conta como relativa e passa,
  /// embora o navegador a leve a outro host; com usuário e senha antes do host, só com <see cref="AllowCredentials"/>.
  /// Não use esta opção para garantir que um link fica no próprio site, como num <c>returnUrl</c>.
  /// </para>
  /// </remarks>
  public bool AllowRelative { get; set; }

  /// <summary>
  /// Aceita URLs com usuário e senha (<c>https://usuario:senha@host</c>). Padrão: false.
  /// </summary>
  /// <remarks>
  /// Com false, uma URL com qualquer coisa antes do <c>@</c> do host é recusada, inclusive a forma
  /// <c>https://banco.com@golpe.com</c>, que leva ao host <c>golpe.com</c> enquanto exibe outro nome, um recurso
  /// comum de phishing. Vale também para a URL relativa ao esquema aceita com <see cref="AllowRelative"/>
  /// (<c>//banco.com@golpe.com</c>, e <c>/\</c> ou <c>///</c> no lugar de <c>//</c>, que o navegador lê do mesmo
  /// jeito). No <c>mailto:</c>, o que vem antes do <c>@</c> é o endereço, e a URL passa. Com true, a URL passa como
  /// está, com as credenciais.
  /// </remarks>
  public bool AllowCredentials { get; set; }

  #endregion

  #region Validate

  /// <summary>
  /// Valida as opções do sanitizador de URL.
  /// </summary>
  /// <exception cref="Tooark.Exceptions.InternalServerErrorException">
  /// Quando a lista de esquemas tem um item em branco, ou quando um esquema é inválido ou está bloqueado.
  /// </exception>
  public void Validate()
  {
    // Um item em branco não tem significado: é uma vírgula a mais ou uma variável vazia, e não pode mudar a lista
    if (AllowedSchemes?.Any(string.IsNullOrWhiteSpace) == true)
    {
      throw new InternalServerErrorException($"Options.Sanitizers.Url.ItemEmpty;{nameof(AllowedSchemes)}");
    }

    SchemeRules.Validate(AllowedSchemes);
  }

  #endregion
}
