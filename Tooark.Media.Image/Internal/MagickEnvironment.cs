using ImageMagick;
using ImageMagick.Configuration;
using Tooark.Exceptions;
using Tooark.Media.Image.Options;

namespace Tooark.Media.Image.Internal;

/// <summary>
/// Prepara o ImageMagick do processo: a política de segurança, a conferência de que ela está valendo e os limites de
/// recursos.
/// </summary>
/// <remarks>
/// <para>
/// A política e os limites são do processo inteiro, e não de uma instância: o ImageMagick lê a política uma vez, na
/// primeira operação, e não a relê. Por isso ela é aplicada no registro do pacote, antes de qualquer imagem, e uma
/// operação proibida confere em seguida que ela está valendo. Se o Magick.NET já tiver sido usado antes no processo, a
/// política não vale, e o registro falha com <c>Media.Image.PolicyNotApplied</c>, em vez de seguir sem ela.
/// </para>
/// <para>
/// A política não depende das opções: ela é o teto (os formatos que o pacote sabe ler e escrever), e as opções só
/// estreitam. Os limites de recursos acompanham as opções finais, aplicados no início da aplicação e na criação do
/// serviço, e entre vários registros vale o maior valor de cada um, para que um registro com limites menores não
/// derrube o processamento de outro.
/// </para>
/// </remarks>
internal static class MagickEnvironment
{
  #region Constants

  /// <summary>
  /// Política de segurança do ImageMagick aplicada pelo pacote.
  /// </summary>
  /// <remarks>
  /// <para>
  /// Segue as políticas <c>policy-secure.xml</c> e <c>policy-websafe.xml</c> do próprio ImageMagick, com uma lista de
  /// permissão no lugar da de proibição. As regras, na ordem (a última que casa vale):
  /// </para>
  /// <list type="bullet">
  /// <item><c>delegate</c>: nenhum programa externo (Ghostscript, ffmpeg, curl, editores).</item>
  /// <item><c>filter</c>: nenhum filtro carregável.</item>
  /// <item><c>path</c>: nenhuma leitura indireta (<c>@arquivo</c>), pipe (<c>|comando</c>), entrada ou saída padrão
  /// (<c>-</c>), descritor de arquivo (<c>fd:</c>) ou travessia de diretório (<c>../</c>).</item>
  /// <item><c>module</c>: nenhum módulo de script, vetor, documento, rede ou janela (MSL, MVG, SVG, PostScript, PDF,
  /// XPS, PCL, texto, URL, HTTP, FTP, vídeo, rótulos).</item>
  /// <item><c>coder</c>: todo codificador recusado; voltam só JPEG, PNG, GIF, WebP, HEIC, HEIF e AVIF para leitura e
  /// JPEG, PNG, WebP e AVIF para escrita. O HEIC está na linha da escrita por ser o módulo que grava o AVIF: a partir
  /// da 7.1.2-38, o ImageMagick confere o formato e o módulo. O binário não tem o codificador para gravar HEIC.</item>
  /// <item><c>resource</c>: nenhum cache de pixels em arquivo mapeado.</item>
  /// <item><c>system</c>: no máximo 16 perfis por imagem, e um <c>%</c> no nome é texto, e não marcador de
  /// formatação.</item>
  /// </list>
  /// <para>
  /// Os limites de memória, tempo e dimensões ficam fora daqui: um limite da política vira teto, e as opções não
  /// conseguiriam aumentá-lo. O texto fica só em ASCII, sem comentários, porque é gravado como arquivo e lido pelo
  /// analisador de XML do próprio ImageMagick.
  /// </para>
  /// </remarks>
  internal const string Policy = """
    <policymap>
      <policy domain="delegate" rights="none" pattern="*" />
      <policy domain="filter" rights="none" pattern="*" />
      <policy domain="path" rights="none" pattern="@*" />
      <policy domain="path" rights="none" pattern="|*" />
      <policy domain="path" rights="none" pattern="-" />
      <policy domain="path" rights="none" pattern="[Ff][Dd]:*" />
      <policy domain="path" rights="none" pattern="*../*" />
      <policy domain="module" rights="none" pattern="{MSL,MVG,SVG,MSVG,RSVG,PS,PS2,PS3,EPS,EPI,EPT,PDF,PDFA,EPDF,AI,XPS,PCL,TEXT,TXT,URL,HTTP,HTTPS,FTP,VIDEO,EPHEMERAL,SHOW,WIN,X,LABEL,CAPTION,PANGO}" />
      <policy domain="coder" rights="none" pattern="*" />
      <policy domain="coder" rights="read" pattern="{JPEG,PNG,GIF,WEBP,HEIC,HEIF,AVIF}" />
      <policy domain="coder" rights="read|write" pattern="{JPEG,PNG,WEBP,AVIF,HEIC}" />
      <policy domain="resource" name="map" value="0" />
      <policy domain="system" name="max-profile-count" value="16" />
      <policy domain="system" name="filename:literal" value="true" />
    </policymap>
    """;

  /// <summary>
  /// Tamanho máximo de um perfil (EXIF, XMP, ICC) aceito na leitura: 16 MiB.
  /// </summary>
  internal const ulong MaxProfileSize = 16UL * 1024 * 1024;

  /// <summary>
  /// Número máximo de imagens numa lista: 1000 quadros.
  /// </summary>
  /// <remarks>
  /// Do GIF, o pacote lê só o primeiro quadro. O decodificador do WebP lê todos os quadros de um WebP animado, e falha
  /// a partir de 1000: por isso o pacote conta os quadros pelo contêiner e recusa o arquivo antes da leitura.
  /// </remarks>
  internal const ulong ListLength = 1_000;

  /// <summary>
  /// Quantos segundos o fim do processo espera a pasta de configuração ser apagada.
  /// </summary>
  /// <remarks>
  /// Apagar a pasta leva milissegundos, mas com a máquina ocupada já passou de 10 segundos.
  /// </remarks>
  internal const int ExitTimeoutSeconds = 2;

  #endregion

  #region Private Static Fields

  /// <summary>
  /// Trava da preparação, que mexe em estado do processo.
  /// </summary>
  private static readonly Lock Gate = new();

  /// <summary>
  /// Indica se a política já foi aplicada e conferida.
  /// </summary>
  private static bool _initialized;

  /// <summary>
  /// Os maiores limites já aplicados, para que um registro não reduza os de outro.
  /// </summary>
  private static (ulong Width, ulong Height, ulong Pixels, ulong Memory, ulong Time) _limits;

  #endregion

  #region Internal Properties

  /// <summary>
  /// A pasta onde os arquivos de configuração do ImageMagick foram gravados, ou nulo antes da preparação.
  /// </summary>
  /// <remarks>
  /// É nova a cada processo e é apagada quando o processo termina. Antes disso, não: o ImageMagick lê parte da
  /// configuração só quando precisa dela (as cores, os limiares), e a pasta tem de continuar lá.
  /// </remarks>
  internal static string? ConfigurationDirectory { get; private set; }

  #endregion

  #region Internal Methods

  /// <summary>
  /// Aplica a política de segurança, na primeira chamada, sem tocar nos limites de recursos.
  /// </summary>
  /// <remarks>
  /// O registro chama este método: a política precisa valer antes de qualquer imagem do processo, e não depende das
  /// opções. Os limites dependem das opções finais, que um <c>Configure</c> à parte ainda completa.
  /// </remarks>
  /// <exception cref="InternalServerErrorException">Quando o Magick.NET não carrega ou a política não está valendo.</exception>
  internal static void ApplyPolicy()
  {
    lock (Gate)
    {
      EnsurePolicy();
    }
  }

  /// <summary>
  /// Aplica a política de segurança (na primeira chamada) e os limites de recursos das opções.
  /// </summary>
  /// <param name="options">As opções já validadas.</param>
  /// <exception cref="InternalServerErrorException">Quando o Magick.NET não carrega ou a política não está valendo.</exception>
  internal static void Apply(MediaImageOptions options)
  {
    lock (Gate)
    {
      EnsurePolicy();
      ApplyLimits(options);
    }
  }

  /// <summary>
  /// Indica se a política do pacote está valendo no processo: uma leitura de um formato proibido é recusada.
  /// </summary>
  /// <returns>Verdadeiro quando a política recusa a leitura.</returns>
  internal static bool IsPolicyEnforced()
  {
    try
    {
      // XC é o formato de "cor sólida": inofensivo, mas fora da lista de permissão da política
      using var probe = new MagickImage("xc:white", new MagickReadSettings { Width = 1, Height = 1 });

      return false;
    }
    catch (MagickPolicyErrorException)
    {
      return true;
    }
  }

  #endregion

  #region Private Methods

  /// <summary>
  /// Apaga a pasta de configuração, sem lançar.
  /// </summary>
  /// <remarks>
  /// Roda no fim do processo, quando uma falha não tem mais a quem ser informada: uma pasta que não pôde ser apagada, ou
  /// não a tempo, fica para a limpeza do diretório temporário.
  /// </remarks>
  /// <param name="path">A pasta a apagar.</param>
  internal static void DeleteDirectory(string path)
  {
    try
    {
      if (Directory.Exists(path))
      {
        Directory.Delete(path, recursive: true);
      }
    }
    catch (IOException)
    {
      // Um arquivo ainda aberto: fica para a limpeza do diretório temporário
    }
    catch (UnauthorizedAccessException)
    {
      // Sem permissão para apagar: fica para a limpeza do diretório temporário
    }
  }

  /// <summary>
  /// Executa uma ação do fim do processo, sem esperar por ela além do prazo.
  /// </summary>
  /// <remarks>
  /// Numa thread própria, porque o pool pode estar ocupado nessa hora, e em segundo plano, para que o processo termine
  /// mesmo com ela no meio do caminho.
  /// </remarks>
  /// <param name="action">A ação a executar.</param>
  /// <param name="timeout">Quanto tempo esperar.</param>
  internal static void RunOnExit(Action action, TimeSpan timeout)
  {
    var thread = new Thread(action.Invoke) { IsBackground = true };

    thread.Start();
    thread.Join(timeout);
  }

  /// <summary>
  /// Grava a política num diretório novo, aponta o ImageMagick para ele, confere que ela está valendo e agenda a
  /// remoção do diretório para o fim do processo.
  /// </summary>
  /// <exception cref="InternalServerErrorException">Quando o Magick.NET não carrega ou a política não está valendo.</exception>
  private static void Initialize()
  {
    bool enforced;

    try
    {
      // Um diretório novo a cada processo: o Magick.NET não sobrescreve um policy.xml que já exista no diretório
      var files = ConfigurationFiles.Default;
      files.Policy.Data = Policy;

      var directory = MagickNET.Initialize(files);
      ConfigurationDirectory = directory;

      // Sem a remoção, uma máquina que reinicia a aplicação acumularia uma pasta por início no diretório temporário
      AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        RunOnExit(() => DeleteDirectory(directory), TimeSpan.FromSeconds(ExitTimeoutSeconds));

      enforced = IsPolicyEnforced();
    }
    catch (Exception exception)
    {
      // A biblioteca nativa que não carrega, ou o diretório temporário sem escrita
      throw new InternalServerErrorException("Media.Image.InitializationFailed", exception);
    }

    // O Magick.NET já tinha sido usado no processo, e a política padrão ficou carregada
    if (!enforced)
    {
      throw new InternalServerErrorException("Media.Image.PolicyNotApplied");
    }
  }

  /// <summary>
  /// Aplica a política na primeira chamada; chamado com o bloqueio já tomado.
  /// </summary>
  /// <exception cref="InternalServerErrorException">Quando o Magick.NET não carrega ou a política não está valendo.</exception>
  private static void EnsurePolicy()
  {
    if (!_initialized)
    {
      Initialize();
      _initialized = true;
    }
  }

  /// <summary>
  /// Aplica os limites de recursos do ImageMagick, mantendo o maior valor de cada um entre os registros.
  /// </summary>
  /// <param name="options">As opções já validadas.</param>
  private static void ApplyLimits(MediaImageOptions options)
  {
    _limits = (
      Math.Max(_limits.Width, (ulong)options.MaxWidth),
      Math.Max(_limits.Height, (ulong)options.MaxHeight),
      Math.Max(_limits.Pixels, (ulong)options.MaxPixels),
      Math.Max(_limits.Memory, (ulong)options.MemoryLimitMegabytes * 1024 * 1024),
      Math.Max(_limits.Time, (ulong)options.TimeoutSeconds)
    );

    // Dimensões e pixels: a conferência do cabeçalho já recusa antes; aqui é a segunda barreira, dentro do decodificador
    ResourceLimits.Width = _limits.Width;
    ResourceLimits.Height = _limits.Height;
    ResourceLimits.Area = _limits.Pixels;
    ResourceLimits.ListLength = ListLength;

    // Memória dos pixels, somando as imagens do processo, e o maior bloco pedido de uma vez
    ResourceLimits.Memory = _limits.Memory;
    ResourceLimits.MaxMemoryRequest = _limits.Memory;

    // Nada em disco: passado o limite de memória, falha, em vez de continuar devagar num arquivo temporário
    ResourceLimits.Disk = 0;

    // Tempo de vida de cada imagem, contado da decodificação; as cópias das variantes herdam o mesmo prazo
    ResourceLimits.Time = _limits.Time;
    ResourceLimits.MaxProfileSize = MaxProfileSize;
  }

  #endregion
}
