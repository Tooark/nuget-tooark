using Tooark.Exceptions;
using Tooark.Http.Internal;

namespace Tooark.Http.Options;

/// <summary>
/// Opções da guarda de saída, que impede uma URL informada pelo usuário de alcançar a rede interna (SSRF).
/// </summary>
/// <remarks>
/// <para>
/// A guarda confere o endereço IP no momento da conexão, depois da resolução de DNS, e não o texto da URL: um nome
/// público que resolve para um endereço interno é recusado do mesmo jeito, e basta um dos endereços de um nome estar
/// bloqueado para o host inteiro ser recusado. A recusa é uma
/// <see cref="Tooark.Http.Exceptions.OutboundBlockedException"/> (400, <c>Http.OutboundBlocked;{host}</c>). As
/// faixas bloqueadas são as de <see cref="Tooark.Http.OutboundGuard"/>; as listas abaixo abrem exceções.
/// </para>
/// <para>
/// Nos clientes do <c>AddTooarkHttpClient</c> e do <c>AddTooarkNamedHttpClient</c>, as opções vêm da subseção
/// <c>OutboundGuard</c> do cliente e da <c>Action</c> do registro; no <c>AddTooarkOutboundGuard</c>, só da
/// <c>Action&lt;OutboundGuardOptions&gt;</c>. Uma entrada inválida nas listas falha no registro do
/// <c>AddTooarkOutboundGuard</c>, e no início da aplicação nos clientes do Tooark, com as opções finais.
/// </para>
/// </remarks>
public class OutboundGuardOptions
{
  #region Properties

  /// <summary>
  /// Liga a guarda de saída. Padrão: false nos clientes do <c>AddTooarkHttpClient</c> e do
  /// <c>AddTooarkNamedHttpClient</c>; true no <c>AddTooarkOutboundGuard</c>.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Ligada, toda conexão do cliente passa pela conferência: uma URL que leva a um endereço bloqueado (loopback, rede
  /// privada, link-local com o endereço de metadados da nuvem, entre outros) falha com
  /// <c>Http.OutboundBlocked;{host}</c> sem que a conexão com o destino seja aberta. Ligue no cliente que chama URLs
  /// informadas pelo usuário, como webhooks.
  /// </para>
  /// <para>
  /// Desligada, o cliente alcança qualquer endereço, inclusive os internos, como precisa o cliente que chama os
  /// serviços da própria rede. No <c>AddTooarkOutboundGuard</c>, false na <c>Action</c> não adiciona a guarda, o que
  /// serve para desligá-la num ambiente.
  /// </para>
  /// <para>
  /// Nos clientes do Tooark, é decidida no registro: informe-a na seção ou na <c>Action</c>, porque num
  /// <c>Configure</c> à parte ela impede a aplicação de subir, com
  /// <c>Options.HttpClient.RegistrationOnly;OutboundGuard.Enabled</c>.
  /// </para>
  /// </remarks>
  public bool Enabled { get; set; }

  /// <summary>
  /// Nomes de host liberados da conferência de endereço. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Um nome exato (<c>api.interna.exemplo.com</c>) ou um sufixo iniciado por ponto (<c>.interna.exemplo.com</c>),
  /// que libera os subdomínios, e não o próprio domínio nem <c>falsainterna.exemplo.com</c>. A comparação ignora
  /// maiúsculas e minúsculas. Um nome liberado é de confiança: a conexão segue para onde ele resolver, mesmo um
  /// endereço interno, e com um proxy de saída ele não é consultado no DNS da aplicação.
  /// </para>
  /// <para>
  /// Só nomes: uma entrada com esquema, porta, caminho, curinga (<c>*.exemplo.com</c>) ou endereço IP falha no
  /// registro com <c>Options.HttpClient.OutboundGuard.AllowedHostInvalid</c>. Uma URL com IP literal não é liberada
  /// por esta lista: use <see cref="AllowedNetworks"/>. Um proxy de saída interno também passa pela conferência e
  /// precisa ser liberado: pelo nome, aqui, ou pela rede, em <see cref="AllowedNetworks"/>, quando é configurado
  /// pelo IP.
  /// </para>
  /// </remarks>
  public string[] AllowedHosts { get; set; } = [];

  /// <summary>
  /// Redes liberadas da lista de bloqueio, em notação CIDR, IPv4 ou IPv6 (<c>10.20.0.0/16</c>, <c>fd00:1::/64</c>).
  /// Padrão: nenhuma.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Um endereço de uma rede liberada passa pela guarda, venha de um nome resolvido ou de um IP literal na URL:
  /// liberar <c>10.20.0.0/16</c> deixa qualquer URL informada pelo usuário alcançar essa rede. Uma rede IPv4 também
  /// cobre a forma mapeada em IPv6 (<c>::ffff:10.20.0.5</c>). Os endereços NAT64, 6to4 e Teredo são bloqueados pelo
  /// IPv4 que carregam, mas não são liberados por ele: libere o bloco IPv6 deles se precisar.
  /// </para>
  /// <para>
  /// Um endereço único é escrito com <c>/32</c> (IPv4) ou <c>/128</c> (IPv6). O endereço base precisa ser o da rede:
  /// <c>10.20.0.1/16</c>, um endereço sem prefixo ou um texto que não é CIDR falha com
  /// <c>Options.HttpClient.OutboundGuard.AllowedNetworkInvalid</c>.
  /// </para>
  /// </remarks>
  public string[] AllowedNetworks { get; set; } = [];

  /// <summary>
  /// Com um proxy de saída, deixa passar o nome de host que a aplicação não consegue resolver. Padrão: false.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com um proxy, quem abre a conexão com o destino é o proxy, e a guarda confere o nome antes de enviar a
  /// requisição, resolvendo-o pelo DNS da própria aplicação. Com false, um nome que não resolve não tem como ser
  /// conferido: a requisição falha como falha de resolução de nome (<c>Http.ConnectionFailed</c>, no serviço), sem
  /// chegar ao proxy.
  /// </para>
  /// <para>
  /// Com true, os nomes que a aplicação não resolve seguem para o proxy sem conferência, e o bloqueio das faixas
  /// internas fica por conta das regras do proxy. Ligue só em redes em que a aplicação não tem DNS para nomes
  /// externos e depende do proxy para resolvê-los. Sem proxy, o nome é resolvido e conferido na própria conexão, e a
  /// opção não tem efeito, a menos que o handler primário do cliente não seja o da guarda: aí o nome é conferido
  /// antes do envio, como com um proxy, e a opção vale. Os nomes de <see cref="AllowedHosts"/> não passam por essa
  /// consulta antes do envio.
  /// </para>
  /// </remarks>
  public bool AllowUnresolvedHostsBehindProxy { get; set; }

  #endregion

  #region Validate

  /// <summary>
  /// Valida as listas de exceção da guarda.
  /// </summary>
  /// <exception cref="InternalServerErrorException">Quando um host ou uma rede da lista é inválido.</exception>
  public void Validate() => _ = OutboundGuardPolicy.Create(this);

  #endregion
}
