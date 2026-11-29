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
/// Com um proxy de saída, a conexão é aberta para o proxy, e é ele quem resolve o nome do destino: a guarda confere
/// só o IP literal na URL, e um nome que resolve para um endereço interno segue para o proxy. O bloqueio das faixas
/// internas fica por conta das regras do proxy.
/// </para>
/// <para>
/// Nos clientes do <c>AddTooarkHttpClient</c> e do <c>AddTooarkNamedHttpClient</c>, as opções vêm da subseção
/// <c>OutboundGuard</c> do cliente e da <c>Action</c> do registro; no <c>AddTooarkOutboundGuard</c>, só da
/// <c>Action&lt;OutboundGuardOptions&gt;</c>. Uma entrada inválida nas listas falha no registro.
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
  /// endereço interno.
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
  /// <c>10.20.0.1/16</c>, um endereço sem prefixo ou um texto que não é CIDR falha no registro com
  /// <c>Options.HttpClient.OutboundGuard.AllowedNetworkInvalid</c>.
  /// </para>
  /// </remarks>
  public string[] AllowedNetworks { get; set; } = [];

  #endregion

  #region Validate

  /// <summary>
  /// Valida as listas de exceção da guarda.
  /// </summary>
  /// <exception cref="InternalServerErrorException">Quando um host ou uma rede da lista é inválido.</exception>
  public void Validate() => _ = OutboundGuardPolicy.Create(this);

  #endregion
}
