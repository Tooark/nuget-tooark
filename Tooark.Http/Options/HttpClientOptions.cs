using Tooark.Exceptions;

namespace Tooark.Http.Options;

/// <summary>
/// Opções de um cliente HTTP do Tooark: endereço base, tempos limite, novas tentativas, circuito e guarda de saída.
/// </summary>
/// <remarks>
/// <para>
/// O cliente padrão lê a seção <c>HttpClient</c> (<see cref="Section"/>) e cada cliente com nome lê
/// <c>HttpClients:{nome}</c> (<see cref="NamedSection"/>). Todas as opções têm padrão, e a seção é opcional. A
/// <c>Action&lt;HttpClientOptions&gt;</c> do registro é aplicada por cima da seção.
/// </para>
/// <para>
/// As opções são conferidas no início da aplicação, com as opções finais, que incluem um <c>services.Configure</c>
/// ou <c>PostConfigure</c> da aplicação, com <c>Options.HttpClient.*</c>: um valor fora da faixa, ou uma combinação
/// que o handler de resiliência recusaria, impede a aplicação de subir, e não falha só na primeira requisição. A
/// conferência vale também com <see cref="Resilience"/> desligado. <see cref="Resilience"/> e
/// <see cref="OutboundGuardOptions.Enabled"/> são decididos no registro: num <c>Configure</c> à parte, impedem a
/// aplicação de subir, com <c>Options.HttpClient.RegistrationOnly;{opção}</c>.
/// </para>
/// </remarks>
public class HttpClientOptions
{
  #region Section

  /// <summary>
  /// Seção de configuração do cliente HTTP.
  /// </summary>
  public const string Section = "HttpClient";

  /// <summary>
  /// Seção de configuração dos clientes HTTP com nome: cada cliente lê <c>HttpClients:{nome}</c>.
  /// </summary>
  /// <remarks>
  /// Fica fora da seção <see cref="Section"/>, que é a do cliente padrão: as duas têm as mesmas chaves, e uma
  /// subseção com o nome de um cliente dentro dela seria uma chave desconhecida para a configuração estrita.
  /// </remarks>
  public const string NamedSection = "HttpClients";

  #endregion

  #region Constants

  /// <summary>
  /// Maior tempo limite aceito, em segundos (uma hora).
  /// </summary>
  public const int MaximumTimeoutSeconds = 3600;

  /// <summary>
  /// Maior quantidade de novas tentativas aceita.
  /// </summary>
  public const int MaximumRetryCount = 10;

  /// <summary>
  /// Maior espera base entre tentativas aceita, em milissegundos (um minuto).
  /// </summary>
  public const int MaximumRetryDelayMilliseconds = 60_000;

  /// <summary>
  /// Menor volume de requisições na janela para o circuito avaliar a taxa de falhas, exigido pelo Polly.
  /// </summary>
  public const int MinimumCircuitBreakerThroughput = 2;

  /// <summary>
  /// Maior janela de amostragem e maior tempo de circuito aberto aceitos, em segundos (um dia).
  /// </summary>
  public const int MaximumCircuitBreakerSeconds = 86_400;

  #endregion

  #region Properties

  /// <summary>
  /// Endereço base das chamadas com URI relativa. Padrão: nenhum.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Precisa ser uma URL absoluta <c>http</c> ou <c>https</c>, sem usuário e senha, consulta ou fragmento; outro
  /// valor impede a aplicação de subir, com <c>Options.HttpClient.BaseAddressInvalid</c>, sem o valor na mensagem.
  /// </para>
  /// <para>
  /// Um endereço com caminho ganha a barra final que faltar: com <c>https://api.exemplo.com/v1</c>, a chamada a
  /// <c>clientes/7</c> vai para <c>/v1/clientes/7</c>. Uma URI relativa que começa com barra substitui o caminho
  /// inteiro: <c>/clientes/7</c> vai para <c>/clientes/7</c>, sem o <c>/v1</c>. Uma URI absoluta passada ao serviço
  /// é usada como está. Sem endereço base, uma URI relativa falha na chamada com
  /// <c>Http.BaseAddressNotConfigured</c>.
  /// </para>
  /// </remarks>
  public string? BaseAddress { get; set; }

  /// <summary>
  /// Tempo limite da chamada inteira, em segundos, de 1 a 3600. Padrão: 30.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Cobre todas as tentativas e as esperas entre elas: quando o tempo acaba, a chamada falha com
  /// <c>GatewayTimeoutException</c> (<c>Http.RequestTimeout</c>, 504), mesmo que ainda restem novas tentativas. Nos
  /// métodos por verbo e no <c>SendAsync</c> do serviço, cobre também a leitura do corpo da resposta, então um corpo
  /// que para de chegar é cortado. No <c>SendStreamingAsync</c>, termina nos cabeçalhos, e o prazo da leitura do
  /// corpo é de quem chama.
  /// </para>
  /// <para>
  /// Vale com <see cref="Resilience"/> ligado ou desligado. Não pode ser menor que
  /// <see cref="AttemptTimeoutSeconds"/>.
  /// </para>
  /// </remarks>
  public int TotalTimeoutSeconds { get; set; } = 30;

  /// <summary>
  /// Tempo limite de cada tentativa, em segundos, de 1 até <see cref="TotalTimeoutSeconds"/>. Padrão: 10.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Conta do início da tentativa até a chegada dos cabeçalhos da resposta. A tentativa que passa do tempo é
  /// cancelada e conta como falha: é tentada de novo, conforme <see cref="RetryCount"/>, e entra na taxa de falhas
  /// do circuito. Igual a <see cref="TotalTimeoutSeconds"/>, uma tentativa lenta consome a chamada inteira e não
  /// sobra tempo para outra.
  /// </para>
  /// <para>
  /// <see cref="CircuitBreakerSamplingSeconds"/> precisa ser pelo menos o dobro deste valor: acima de 15 s por
  /// tentativa, suba também a janela do circuito. Só vale com <see cref="Resilience"/> ligado.
  /// </para>
  /// </remarks>
  public int AttemptTimeoutSeconds { get; set; } = 10;

  /// <summary>
  /// Quantas novas tentativas são feitas depois da primeira, de 0 a 10. Padrão: 3.
  /// </summary>
  /// <remarks>
  /// <para>
  /// A chamada é tentada de novo quando a tentativa falha na conexão (conexão recusada, nome não resolvido, falha de
  /// TLS), passa de <see cref="AttemptTimeoutSeconds"/> ou recebe as respostas 408, 429 e 5xx. Os demais 4xx, a
  /// recusa da guarda de saída e o circuito aberto não são tentados de novo. Com 3, uma chamada faz até 4 envios,
  /// todos dentro de <see cref="TotalTimeoutSeconds"/>.
  /// </para>
  /// <para>
  /// Zero desliga as novas tentativas de todos os verbos. POST e PATCH seguem <see cref="RetryNonIdempotentMethods"/>.
  /// Só vale com <see cref="Resilience"/> ligado.
  /// </para>
  /// </remarks>
  public int RetryCount { get; set; } = 3;

  /// <summary>
  /// Tenta de novo também POST e PATCH. Padrão: false.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com false, a falha de um POST ou de um PATCH é devolvida na primeira tentativa, tanto numa resposta 5xx quanto
  /// numa falha de conexão ou num tempo limite, e os demais verbos continuam sendo tentados de novo. A falha continua
  /// contando para o circuito. A regra olha o verbo da requisição, então vale também para o <c>SendAsync</c>, o
  /// <c>SendStreamingAsync</c> e os métodos com ajuste da requisição.
  /// </para>
  /// <para>
  /// Com true, POST e PATCH são tentados de novo como os demais verbos. Os dois não são idempotentes: a nova
  /// tentativa pode repetir o efeito de uma chamada que o serviço chamado já tinha processado (um pedido criado duas
  /// vezes, uma cobrança feita duas vezes). Ligue só quando o serviço chamado é idempotente, por exemplo quando aceita
  /// uma chave de idempotência. Sem efeito com <see cref="RetryCount"/> 0 ou <see cref="Resilience"/> desligado. Na
  /// 4.x, onde a opção surgiu (v4.11.0), o padrão era true.
  /// </para>
  /// </remarks>
  public bool RetryNonIdempotentMethods { get; set; }

  /// <summary>
  /// Espera base entre as tentativas, em milissegundos, de 0 a 60000. Padrão: 2000.
  /// </summary>
  /// <remarks>
  /// A espera cresce de forma exponencial a cada nova tentativa, com variação aleatória, para que muitos clientes
  /// não tentem de novo no mesmo instante: com 2000, as esperas ficam em torno de 2, 4 e 8 segundos. Zero tenta de
  /// novo sem esperar. Quando a resposta traz o cabeçalho <c>Retry-After</c>, a espera daquela tentativa segue o
  /// cabeçalho; se ela não couber no tempo que resta da chamada, a resposta volta na hora, sem nova tentativa.
  /// Tentativas e esperas precisam caber em <see cref="TotalTimeoutSeconds"/>. Só vale com
  /// <see cref="Resilience"/> ligado.
  /// </remarks>
  public int RetryDelayMilliseconds { get; set; } = 2000;

  /// <summary>
  /// Fração das tentativas com falha, de 0 a 1, que abre o circuito. Padrão: 0.1 (10%).
  /// </summary>
  /// <remarks>
  /// <para>
  /// Conta como falha a tentativa que falha na conexão, passa de <see cref="AttemptTimeoutSeconds"/> ou recebe 408,
  /// 429 ou 5xx, inclusive a de um POST ou de um PATCH que não é tentado de novo. A cada falha, a fração é calculada
  /// sobre as tentativas dos últimos <see cref="CircuitBreakerSamplingSeconds"/>, desde que elas somem pelo menos
  /// <see cref="CircuitBreakerMinimumThroughput"/>: com os padrões, 10 falhas em 100 tentativas nos últimos 30 s
  /// abrem o circuito.
  /// </para>
  /// <para>
  /// Com o circuito aberto, as chamadas do cliente falham na hora, sem chegar ao serviço chamado, com
  /// <c>ServiceUnavailableException</c> (<c>Http.CircuitOpen</c>, 503), por <see cref="CircuitBreakerBreakSeconds"/>.
  /// O circuito é um só por cliente, qualquer que seja o host de cada chamada. Um valor maior tolera mais falhas;
  /// com 1, o circuito só abre quando todas as tentativas da janela falham. Só vale com <see cref="Resilience"/>
  /// ligado.
  /// </para>
  /// </remarks>
  public double CircuitBreakerFailureRatio { get; set; } = 0.1;

  /// <summary>
  /// Quantas tentativas a janela precisa juntar para a fração de falhas ser avaliada, no mínimo 2. Padrão: 100.
  /// </summary>
  /// <remarks>
  /// Abaixo desse volume o circuito não abre, qualquer que seja a fração: com 100, um cliente que faz menos de 100
  /// tentativas em <see cref="CircuitBreakerSamplingSeconds"/> nunca abre o circuito, mesmo com todas falhando.
  /// Diminua num cliente de pouco tráfego em que o circuito deve proteger o serviço chamado; aumente num cliente que
  /// chama muitos hosts sem relação entre si (webhooks), para que as falhas de alguns não abram o circuito para todos.
  /// Só vale com <see cref="Resilience"/> ligado.
  /// </remarks>
  public int CircuitBreakerMinimumThroughput { get; set; } = 100;

  /// <summary>
  /// Janela, em segundos, em que as tentativas são contadas para o circuito. Padrão: 30.
  /// </summary>
  /// <remarks>
  /// <para>
  /// A fração de falhas e o volume mínimo consideram só as tentativas dessa janela. Uma janela maior junta o volume
  /// mínimo num cliente de pouco tráfego, mas guarda as falhas por mais tempo; uma menor reage só às falhas recentes.
  /// </para>
  /// <para>
  /// Vai do dobro de <see cref="AttemptTimeoutSeconds"/> (20, com o padrão de 10 s por tentativa) a 86400, um dia;
  /// fora disso, o registro falha com <c>Options.HttpClient.CircuitBreakerSamplingInvalid</c>. Só vale com
  /// <see cref="Resilience"/> ligado.
  /// </para>
  /// </remarks>
  public int CircuitBreakerSamplingSeconds { get; set; } = 30;

  /// <summary>
  /// Quanto tempo, em segundos, o circuito fica aberto, de 1 a 86400. Padrão: 5.
  /// </summary>
  /// <remarks>
  /// Durante esse tempo, as chamadas do cliente falham na hora com <c>Http.CircuitOpen</c> (503). Passado o tempo, a
  /// próxima chamada vai como teste, e as demais continuam recusadas até ela terminar: se der certo, o circuito fecha
  /// e as falhas contadas são zeradas; se falhar, o circuito abre de novo pelo mesmo tempo. Um tempo maior alivia
  /// mais o serviço chamado e deixa a aplicação mais tempo sem ele. Só vale com <see cref="Resilience"/> ligado.
  /// </remarks>
  public int CircuitBreakerBreakSeconds { get; set; } = 5;

  /// <summary>
  /// Liga o handler de resiliência: novas tentativas, circuito, tempo limite por tentativa e limite de requisições
  /// simultâneas. Padrão: true.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Com false, nada é tentado de novo e o cliente fica sem circuito, sem tempo limite por tentativa e sem limite de
  /// requisições simultâneas: as opções de novas tentativas e de circuito deixam de ter efeito, mas continuam sendo
  /// conferidas. O <see cref="TotalTimeoutSeconds"/> continua valendo, pelo <c>HttpClient.Timeout</c> e pelo serviço.
  /// Decidido no registro: informe-o na seção ou na <c>Action</c>, porque num <c>Configure</c> à parte ele impede a
  /// aplicação de subir, com <c>Options.HttpClient.RegistrationOnly;Resilience</c>.
  /// </para>
  /// <para>
  /// Desligue quando outra camada já faz as novas tentativas (uma malha de serviços, um handler da própria
  /// aplicação) e as duas multiplicariam os envios.
  /// </para>
  /// </remarks>
  public bool Resilience { get; set; } = true;

  /// <summary>
  /// Guarda de saída contra SSRF deste cliente. Padrão: desligada.
  /// </summary>
  /// <remarks>
  /// Lida de <c>HttpClient:OutboundGuard</c>, ou de <c>HttpClients:{nome}:OutboundGuard</c> num cliente com nome.
  /// Ligada, a guarda fica depois do handler de resiliência: um destino recusado falha com
  /// <c>Http.OutboundBlocked</c> na primeira tentativa, sem ser tentado de novo nem contar para o circuito. Veja
  /// <see cref="OutboundGuardOptions"/>.
  /// </remarks>
  public OutboundGuardOptions OutboundGuard { get; set; } = new();

  #endregion

  #region Validate

  /// <summary>
  /// Valida as opções, falhando quando um valor está fora da faixa ou quando a combinação seria recusada pelo handler
  /// de resiliência.
  /// </summary>
  /// <exception cref="InternalServerErrorException">Quando alguma opção é inválida.</exception>
  public void Validate()
  {
    // O valor não vai na mensagem: um endereço com usuário e senha levaria a credencial para o log
    if (!TryGetBaseAddress(out _))
    {
      throw new InternalServerErrorException("Options.HttpClient.BaseAddressInvalid");
    }

    OptionsGuard.Range("Options.HttpClient.TotalTimeoutInvalid", TotalTimeoutSeconds, 1, MaximumTimeoutSeconds);

    // O handler de resiliência recusa uma tentativa mais longa que a chamada inteira
    OptionsGuard.Range("Options.HttpClient.AttemptTimeoutInvalid", AttemptTimeoutSeconds, 1, TotalTimeoutSeconds);

    OptionsGuard.Range("Options.HttpClient.RetryCountInvalid", RetryCount, 0, MaximumRetryCount);

    OptionsGuard.Range(
      "Options.HttpClient.RetryDelayInvalid",
      RetryDelayMilliseconds,
      0,
      MaximumRetryDelayMilliseconds
    );

    // O double.NaN falha nas duas comparações, por isso a faixa é conferida pela forma positiva
    if (!(CircuitBreakerFailureRatio >= 0 && CircuitBreakerFailureRatio <= 1))
    {
      throw new InternalServerErrorException("Options.HttpClient.CircuitBreakerFailureRatioInvalid");
    }

    if (CircuitBreakerMinimumThroughput < MinimumCircuitBreakerThroughput)
    {
      throw new InternalServerErrorException(
        $"Options.HttpClient.CircuitBreakerMinimumThroughputInvalid;{MinimumCircuitBreakerThroughput}");
    }

    // O handler de resiliência exige a janela com pelo menos o dobro do tempo limite da tentativa: menor que
    // isso, uma tentativa lenta sai da janela antes de ser contada
    var minimumSampling = AttemptTimeoutSeconds * 2;

    OptionsGuard.Range(
      "Options.HttpClient.CircuitBreakerSamplingInvalid",
      CircuitBreakerSamplingSeconds,
      minimumSampling,
      MaximumCircuitBreakerSeconds
    );

    OptionsGuard.Range(
      "Options.HttpClient.CircuitBreakerBreakInvalid",
      CircuitBreakerBreakSeconds,
      1,
      MaximumCircuitBreakerSeconds
    );

    OutboundGuard.Validate();
  }

  #endregion

  #region Internal Methods

  /// <summary>
  /// Monta o endereço base a partir do texto configurado.
  /// </summary>
  /// <param name="baseAddress">O endereço base, com a barra final, ou nulo quando não há endereço configurado.</param>
  /// <returns>Falso quando o texto configurado não é uma URL absoluta <c>http</c> ou <c>https</c> sem consulta.</returns>
  internal bool TryGetBaseAddress(out Uri? baseAddress)
  {
    baseAddress = null;

    if (string.IsNullOrWhiteSpace(BaseAddress))
    {
      return true;
    }

    if (!OptionsGuard.IsHttpUrl(BaseAddress.Trim(), requireHttps: false, out var uri)
      || !string.IsNullOrEmpty(uri.Query)
      || !string.IsNullOrEmpty(uri.Fragment)
      || !string.IsNullOrEmpty(uri.UserInfo))
    {
      return false;
    }

    // Sem a barra final, a combinação com uma URI relativa descarta o último segmento do caminho
    baseAddress = uri.AbsolutePath.EndsWith('/') ? uri : new UriBuilder(uri) { Path = uri.AbsolutePath + "/" }.Uri;

    return true;
  }

  #endregion
}
