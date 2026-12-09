using Tooark.Exceptions;

namespace Tooark.Secrets.Options;

/// <summary>
/// Classe que representa as opções comuns aos provedores de segredos.
/// </summary>
/// <remarks>
/// <para>
/// Cada provedor estende estas opções com as próprias (região, projeto, endereço) e as lê da mesma seção
/// <c>Secrets</c>, tanto na fonte de configuração quanto no registro do <see cref="Interfaces.ISecretService"/>. A
/// credencial de acesso ao cofre nunca vem do cofre: ela vem do ambiente (role da AWS, Application Default
/// Credentials do Google, auth Kubernetes ou AppRole no Vault).
/// </para>
/// <para>
/// A fonte de configuração confere as opções ao ser adicionada; o registro do <see cref="Interfaces.ISecretService"/>
/// confere a seção ali e os valores no início da aplicação, com as opções finais, que incluem um
/// <c>services.Configure</c> ou <c>PostConfigure</c> da aplicação. Um valor inválido impede a aplicação de subir. Com
/// a configuração estrita do Tooark, ligada por padrão, uma chave da seção que o provedor em uso não conhece falha no
/// registro.
/// </para>
/// </remarks>
public class SecretsOptions
{
  #region Section

  /// <summary>
  /// Seção de configuração dos segredos.
  /// </summary>
  public const string Section = "Secrets";

  /// <summary>
  /// Maior valor aceito em <see cref="TimeoutSeconds"/>: 300 segundos (5 minutos).
  /// </summary>
  public const int MaximumTimeoutSeconds = 300;

  #endregion

  #region Properties

  /// <summary>
  /// Expande em chaves filhas os valores da fonte de configuração que são objetos JSON. Padrão: false.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com true, o segredo <c>arkuest/prod</c> (o próprio prefixo) com <c>{"Jwt": {"Secret": "..."}}</c> vira a chave
  /// <c>Jwt:Secret</c>, e um segredo <c>arkuest/prod/Storage</c> com <c>{"Bucket": "..."}</c> vira
  /// <c>Storage:Bucket</c>; listas viram índices (<c>Hosts:0</c>, <c>Hosts:1</c>). Serve para guardar várias chaves
  /// num documento só, como o segredo "chave e valor" do Secrets Manager.
  /// </para>
  /// <para>
  /// Com false, o valor fica como texto, mesmo quando é JSON, e o segredo com o nome exato do prefixo é ignorado,
  /// porque não tem chave onde ficar. É o que serve para um segredo por chave, como uma chave de conta de serviço do
  /// Google em <c>Storage:CredentialsJson</c>.
  /// </para>
  /// <para>
  /// A expansão vale para todo valor da fonte que é um objeto JSON: com true, um segredo que guarda uma chave de conta
  /// de serviço também vira chaves. Os textos dentro do objeto nunca são lidos de novo como JSON, então essa chave,
  /// guardada como texto dentro do documento, continua inteira. Não afeta o <see cref="Interfaces.ISecretService"/>.
  /// </para>
  /// </remarks>
  public bool ExpandJson { get; set; }

  /// <summary>
  /// Deixa a aplicação subir quando a fonte de configuração não consegue ler o cofre. Padrão: false.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com false, qualquer falha na carga (cofre fora do ar, acesso negado, credencial ausente ou o fim de
  /// <see cref="TimeoutSeconds"/>) impede a aplicação de subir, com <c>Secrets.LoadFailed;{cofre}</c> e o erro
  /// original na <c>InnerException</c>.
  /// </para>
  /// <para>
  /// Com true, a falha é ignorada sem aviso e a aplicação sobe sem nenhuma chave do cofre: as opções que viriam dele
  /// ficam com o valor das outras fontes ou com o padrão. Útil em desenvolvimento, sem acesso ao cofre. Não cobre os
  /// erros das próprias opções (endereço inválido, projeto ausente, fonte sem prefixo), que continuam impedindo a
  /// aplicação de subir, nem as leituras do <see cref="Interfaces.ISecretService"/>.
  /// </para>
  /// </remarks>
  public bool Optional { get; set; }

  /// <summary>
  /// Tempo máximo, em segundos, da carga da fonte de configuração no startup. Padrão: 30.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Conta a carga inteira: todas as listagens e leituras do cofre, inclusive o login, quando há. O startup fica
  /// parado até a carga terminar ou o prazo acabar; passado o prazo, a carga é cancelada e conta como falha (veja
  /// <see cref="Optional"/>). Aumente para um cofre distante ou com muitas entradas; diminua para a aplicação desistir
  /// antes quando o cofre não responde.
  /// </para>
  /// <para>
  /// Não vale para as leituras do <see cref="Interfaces.ISecretService"/>, que seguem o <c>CancellationToken</c> de
  /// quem chama e o tempo de cada chamada do provedor (no Vault, o <c>RequestTimeoutSeconds</c>; na AWS e no Google,
  /// o padrão do cliente de cada um). Aceita de 1 a <see cref="MaximumTimeoutSeconds"/> segundos (300); fora
  /// disso a aplicação não sobe, com <c>Options.Secrets.TimeoutInvalid</c>, mesmo com <see cref="Optional"/>.
  /// </para>
  /// </remarks>
  public int TimeoutSeconds { get; set; } = 30;

  /// <summary>
  /// Tempo, em minutos, que um valor lido pelo <see cref="Interfaces.ISecretService"/> fica em cache. Padrão: 5.
  /// Zero desliga o cache.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Durante esse tempo, uma nova leitura do mesmo nome devolve o valor guardado, sem chamar o cofre: menos latência e
  /// menos chamadas ao cofre, mas um segredo rotacionado só aparece depois que o valor guardado vence. Com zero, cada
  /// leitura vai ao cofre. Valores negativos impedem a aplicação de subir, com
  /// <c>Options.Secrets.CacheMinutesInvalid</c>.
  /// </para>
  /// <para>
  /// O cache fica na memória do processo, por nome, com a caixa exata. Um segredo inexistente não entra no cache, para
  /// ser lido assim que for criado. O valor vencido sai da memória na leitura seguinte do mesmo nome, antes da consulta
  /// ao cofre, mesmo que ela falhe ou não encontre o segredo; um nome que não é lido de novo fica guardado. O
  /// <c>GetFieldAsync</c> usa o mesmo cache. Não afeta a fonte de configuração, lida uma vez no startup.
  /// </para>
  /// </remarks>
  public int CacheMinutes { get; set; } = 5;

  #endregion

  #region Validate

  /// <summary>
  /// Valida as opções.
  /// </summary>
  /// <exception cref="InternalServerErrorException">Quando o tempo limite ou o cache estão fora do intervalo aceito.</exception>
  public virtual void Validate()
  {
    // Fora do intervalo, o startup ficaria preso por horas ou a carga estouraria o temporizador e, com a fonte
    // opcional, a aplicação subiria sem os valores do cofre
    OptionsGuard.Range("Options.Secrets.TimeoutInvalid", TimeoutSeconds, 1, MaximumTimeoutSeconds);

    if (CacheMinutes < 0)
    {
      throw new InternalServerErrorException("Options.Secrets.CacheMinutesInvalid");
    }
  }

  #endregion
}
