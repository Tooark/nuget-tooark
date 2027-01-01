using System.Reflection;
using ImageMagick;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tooark.Exceptions;
using Tooark.Media.Image.Injections;
using Tooark.Media.Image.Interfaces;
using Tooark.Media.Image.Internal;
using Tooark.Media.Image.Options;
using Tooark.Utils.Enums;

namespace Tooark.Tests.Media.Image;

/// <summary>
/// Testes das opções, do registro e da preparação do ImageMagick do processo.
/// </summary>
public class MediaImageOptionsTests
{
  static MediaImageOptionsTests()
  {
    // A política vem antes de qualquer uso do ImageMagick, também nesta classe
    GarantirPolitica();
  }

  // Força o construtor estático das amostras, que registra o pacote
  private static void GarantirPolitica() => _ = AmostrasDeImagem.GifAnimado.Length;

  // Monta a configuração com a seção informada
  private static IConfiguration Configuracao(Dictionary<string, string?> valores) =>
    new ConfigurationBuilder().AddInMemoryCollection(valores).Build();

  // Os padrões do Tooark
  [Fact]
  public void Defaults_ShouldBeTheDocumentedValues()
  {
    // Act
    var opcoes = new MediaImageOptions();

    // Assert
    Assert.Equal("Media:Image", MediaImageOptions.Section);
    Assert.Equal(26_214_400, opcoes.MaxInputBytes);
    Assert.Equal(16_384, opcoes.MaxWidth);
    Assert.Equal(16_384, opcoes.MaxHeight);
    Assert.Equal(50_000_000, opcoes.MaxPixels);
    Assert.Equal(80, opcoes.DefaultQuality);
    Assert.Null(opcoes.AllowedFormats);
    Assert.True(opcoes.StripMetadata);
    Assert.False(opcoes.RejectAnimated);
    Assert.Equal(1_024, opcoes.MemoryLimitMegabytes);
    Assert.Equal(60, opcoes.TimeoutSeconds);
    Assert.Equal(
      new HashSet<EFileFormat> { EFileFormat.Jpeg, EFileFormat.Png, EFileFormat.Gif, EFileFormat.WebP, EFileFormat.Heic, EFileFormat.Avif },
      opcoes.ResolveFormats());
  }

  // Um valor fora da faixa falha na validação, com a chave e a faixa na mensagem
  [Theory]
  [InlineData("MaxInputBytes", 0L, "1;1073741824")]
  [InlineData("MaxInputBytes", 1_073_741_825L, "1;1073741824")]
  [InlineData("MaxWidth", 0L, "1;65535")]
  [InlineData("MaxHeight", 65_536L, "1;65535")]
  [InlineData("MaxPixels", 0L, "1;1000000000")]
  [InlineData("DefaultQuality", 101L, "1;100")]
  [InlineData("MemoryLimitMegabytes", 63L, "64;65536")]
  [InlineData("TimeoutSeconds", 3_601L, "1;3600")]
  public void Validate_ShouldRejectValuesOutOfRange(string opcao, long valor, string faixa)
  {
    // Arrange
    var opcoes = new MediaImageOptions();
    var propriedade = typeof(MediaImageOptions).GetProperty(opcao, BindingFlags.Public | BindingFlags.Instance)!;
    propriedade.SetValue(opcoes, Convert.ChangeType(valor, propriedade.PropertyType));

    // Act
    var excecao = Assert.Throws<InternalServerErrorException>(opcoes.Validate);

    // Assert
    Assert.Equal($"Options.Media.Image.ValueInvalid;{opcao};{faixa}", excecao.Message);
  }

  // Os nomes dos formatos não diferenciam maiúsculas; um formato fora do teto e a lista vazia falham
  [Fact]
  public void Validate_ShouldCheckTheAllowedFormats()
  {
    // Arrange
    var minusculas = new MediaImageOptions { AllowedFormats = [" heic ", "AVIF", "heif"] };
    var bmp = new MediaImageOptions { AllowedFormats = ["Jpeg", "Bmp"] };
    var vazia = new MediaImageOptions { AllowedFormats = [] };

    // Act & Assert
    Assert.Equal(new HashSet<EFileFormat> { EFileFormat.Heic, EFileFormat.Avif, EFileFormat.Heif }, minusculas.ResolveFormats());
    Assert.Equal("Options.Media.Image.FormatNotSupported;Bmp", Assert.Throws<InternalServerErrorException>(bmp.Validate).Message);
    Assert.Equal("Options.Media.Image.FormatsRequired", Assert.Throws<InternalServerErrorException>(vazia.Validate).Message);
  }

  // A lista do appsettings substitui a padrão inteira, sem somar
  [Fact]
  public void AddTooarkMediaImage_ShouldReplaceTheDefaultFormats_WithTheConfiguredList()
  {
    // Arrange
    var configuracao = Configuracao(new()
    {
      ["Media:Image:AllowedFormats:0"] = "Png",
      ["Media:Image:MaxInputBytes"] = "1048576",
      ["Media:Image:RejectAnimated"] = "true"
    });

    // Act
    var opcoes = new ServiceCollection()
      .AddTooarkMediaImage(configuracao)
      .BuildServiceProvider()
      .GetRequiredService<IOptions<MediaImageOptions>>().Value;

    // Assert
    Assert.Equal(new HashSet<EFileFormat> { EFileFormat.Png }, opcoes.ResolveFormats());
    Assert.Equal(1_048_576, opcoes.MaxInputBytes);
    Assert.True(opcoes.RejectAnimated);
  }

  // Confere as opções como o host faz ao subir (ValidateOnStart)
  private static void ValidateOnStart(IServiceCollection services)
  {
    using var provider = services.BuildServiceProvider();
    provider.GetRequiredService<IStartupValidator>().Validate();
  }

  // A Action vem por cima da seção, e uma configuração inválida impede o início da aplicação
  [Fact]
  public void AddTooarkMediaImage_ShouldThrowOnStart_WhenTheSectionIsInvalid()
  {
    // Arrange
    var configuracao = Configuracao(new() { ["Media:Image:DefaultQuality"] = "90" });
    var invalida = new ServiceCollection().AddTooarkMediaImage(Configuracao(new() { ["Media:Image:TimeoutSeconds"] = "0" }));

    // Act
    var opcoes = new ServiceCollection()
      .AddTooarkMediaImage(configuracao, options => options.DefaultQuality = 70)
      .BuildServiceProvider()
      .GetRequiredService<IOptions<MediaImageOptions>>().Value;
    var excecao = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(invalida));

    // Assert
    Assert.Equal(70, opcoes.DefaultQuality);
    Assert.Equal("Options.Media.Image.ValueInvalid;TimeoutSeconds;1;3600", excecao.Message);
  }

  // Um valor inválido num services.Configure à parte também impede o início da aplicação, e não espera o primeiro
  // processamento
  [Fact]
  public void AddTooarkMediaImage_WithInvalidValueFromASeparateConfigure_ShouldThrowOnStart()
  {
    // Arrange
    var servicos = new ServiceCollection().AddTooarkMediaImage();
    servicos.Configure<MediaImageOptions>(options => options.MemoryLimitMegabytes = 0);

    // Act
    var excecao = Assert.Throws<InternalServerErrorException>(() => ValidateOnStart(servicos));

    // Assert
    Assert.StartsWith("Options.Media.Image.ValueInvalid;MemoryLimitMegabytes;", excecao.Message);
  }

  // Um valor inválido da seção corrigido num PostConfigure à parte deixa a aplicação subir, com o valor final
  [Fact]
  public void AddTooarkMediaImage_WithValueFixedInAPostConfigure_ShouldStart()
  {
    // Arrange
    var servicos = new ServiceCollection().AddTooarkMediaImage(Configuracao(new() { ["Media:Image:TimeoutSeconds"] = "0" }));
    servicos.PostConfigure<MediaImageOptions>(options => options.TimeoutSeconds = 30);
    using var provedor = servicos.BuildServiceProvider();

    // Act
    var excecao = Record.Exception(provedor.GetRequiredService<IStartupValidator>().Validate);

    // Assert
    Assert.Null(excecao);
    Assert.Equal(30, provedor.GetRequiredService<IOptions<MediaImageOptions>>().Value.TimeoutSeconds);
  }

  // Sem host, um valor inválido falha na primeira injeção do serviço, e não no registro
  [Fact]
  public void AddTooarkMediaImage_WithInvalidValueAndWithoutHost_ShouldThrowOnFirstUse()
  {
    // Arrange
    using var provedor = new ServiceCollection().AddTooarkMediaImage(options => options.TimeoutSeconds = 0).BuildServiceProvider();

    // Act
    var excecao = Assert.Throws<InternalServerErrorException>(() => provedor.GetRequiredService<IImageProcessor>());

    // Assert
    Assert.Equal("Options.Media.Image.ValueInvalid;TimeoutSeconds;1;3600", excecao.Message);
  }

  // Uma chave desconhecida na seção continua falhando no registro
  [Fact]
  public void AddTooarkMediaImage_WithUnknownKey_ShouldThrowAtRegistration()
  {
    // Act
    var excecao = Assert.Throws<InternalServerErrorException>(
      () => new ServiceCollection().AddTooarkMediaImage(Configuracao(new() { ["Media:Image:Timeout"] = "30" })));

    // Assert
    Assert.Equal("Options.Configuration.UnknownKey;Media:Image;Timeout", excecao.Message);
  }

  // O serviço entra como singleton, e um segundo registro não troca as opções
  [Fact]
  public void AddTooarkMediaImage_ShouldRegisterOnce()
  {
    // Arrange
    var servicos = new ServiceCollection()
      .AddTooarkMediaImage(options => options.DefaultQuality = 50)
      .AddTooarkMediaImage(options => options.DefaultQuality = 90);

    // Act
    using var provedor = servicos.BuildServiceProvider();

    // Assert
    Assert.Single(servicos, descritor => descritor.ServiceType == typeof(IImageProcessor));
    Assert.Equal(ServiceLifetime.Singleton, servicos.Single(descritor => descritor.ServiceType == typeof(IImageProcessor)).Lifetime);
    Assert.Same(provedor.GetRequiredService<IImageProcessor>(), provedor.GetRequiredService<IImageProcessor>());
    Assert.Equal(50, provedor.GetRequiredService<IOptions<MediaImageOptions>>().Value.DefaultQuality);
  }

  // Argumentos nulos são erro de quem chamou
  [Fact]
  public void AddTooarkMediaImage_ShouldRejectNullArguments()
  {
    // Act & Assert
    Assert.Throws<ArgumentNullException>(() => TooarkDependencyInjection.AddTooarkMediaImage(null!));
    Assert.Throws<ArgumentNullException>(() => new ServiceCollection().AddTooarkMediaImage((IConfiguration)null!));
  }

  // A política do pacote está valendo no processo: um formato fora da lista é recusado pelo próprio ImageMagick
  [Fact]
  public void Policy_ShouldBeEnforcedInTheProcess()
  {
    // Act & Assert
    Assert.True(MagickEnvironment.IsPolicyEnforced());
    Assert.Throws<MagickPolicyErrorException>(() => new MagickImage(
      "<svg xmlns='http://www.w3.org/2000/svg' width='4' height='4'/>"u8.ToArray(),
      new MagickReadSettings { Format = MagickFormat.Svg }));

    // O GIF é lido, mas não é formato de saída; o BMP não entra nem sai
    using var gif = new MagickImage(AmostrasDeImagem.GifAnimado, new MagickReadSettings { Format = MagickFormat.Gif });
    Assert.Throws<MagickPolicyErrorException>(() => gif.ToByteArray(MagickFormat.Gif));
    Assert.Throws<MagickPolicyErrorException>(() => gif.ToByteArray(MagickFormat.Bmp));
  }

  // A configuração fica numa pasta própria do processo, que existe enquanto ele roda
  [Fact]
  public void ConfigurationDirectory_ShouldHoldThePolicyWhileTheProcessRuns()
  {
    // Arrange: o registro do pacote prepara o ImageMagick, se ainda não foi preparado
    new ServiceCollection().AddTooarkMediaImage();

    // Assert
    var pasta = MagickEnvironment.ConfigurationDirectory;
    Assert.NotNull(pasta);
    Assert.True(File.Exists(Path.Combine(pasta, "policy.xml")));
    Assert.StartsWith(Path.GetFullPath(Path.GetTempPath()), Path.GetFullPath(pasta), StringComparison.OrdinalIgnoreCase);
  }

  // A remoção do fim do processo apaga a pasta com o conteúdo e não lança quando ela já não existe
  [Fact]
  public void DeleteDirectory_ShouldRemoveTheFolderAndIgnoreAMissingOne()
  {
    // Arrange: uma pasta à parte, para não apagar a configuração que o processo de testes ainda usa
    var pasta = Path.Combine(Path.GetTempPath(), $"tooark-magick-{Guid.NewGuid():N}");
    Directory.CreateDirectory(Path.Combine(pasta, "sub"));
    File.WriteAllText(Path.Combine(pasta, "policy.xml"), "<policymap />");

    // Act
    MagickEnvironment.DeleteDirectory(pasta);
    MagickEnvironment.DeleteDirectory(pasta);

    // Assert
    Assert.False(Directory.Exists(pasta));
  }

  // O fim do processo espera a remoção da pasta, mas só até o prazo: uma remoção lenta não segura o encerramento
  [Fact]
  public void RunOnExit_ShouldWaitForTheActionOnlyUntilTheTimeout()
  {
    // Arrange
    using var liberada = new ManualResetEventSlim();
    using var terminou = new ManualResetEventSlim();
    var rapida = false;

    // Act: a primeira ação termina a tempo; a segunda só termina depois que o método já voltou
    MagickEnvironment.RunOnExit(() => rapida = true, TimeSpan.FromSeconds(30));
    MagickEnvironment.RunOnExit(
      () =>
      {
        liberada.Wait(TimeSpan.FromSeconds(30));
        terminou.Set();
      },
      TimeSpan.FromMilliseconds(50));
    var terminouAntes = terminou.IsSet;
    liberada.Set();

    // Assert
    Assert.True(rapida);
    Assert.False(terminouAntes);
    Assert.True(terminou.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken));
  }

  // A política nega por padrão e libera só os formatos do pacote
  [Fact]
  public void Policy_ShouldDenyByDefault()
  {
    // Assert
    Assert.Contains("<policy domain=\"coder\" rights=\"none\" pattern=\"*\" />", MagickEnvironment.Policy, StringComparison.Ordinal);
    Assert.Contains("<policy domain=\"delegate\" rights=\"none\" pattern=\"*\" />", MagickEnvironment.Policy, StringComparison.Ordinal);
    Assert.Contains("pattern=\"{JPEG,PNG,GIF,WEBP,HEIC,HEIF,AVIF}\"", MagickEnvironment.Policy, StringComparison.Ordinal);
    Assert.Contains("pattern=\"{JPEG,PNG,WEBP,AVIF,HEIC}\"", MagickEnvironment.Policy, StringComparison.Ordinal);
    Assert.All(MagickEnvironment.Policy, caractere => Assert.True(caractere < 128));
  }

  // Os limites do ImageMagick seguem as opções, sem disco, e nunca diminuem entre registros
  [Fact]
  public void Limits_ShouldFollowTheLargestRegistration()
  {
    // Act: os limites entram quando o serviço é criado, e o segundo registro pede menos memória que o padrão
    foreach (var memoria in new[] { new MediaImageOptions().MemoryLimitMegabytes, 64 })
    {
      using var provedor = new ServiceCollection()
        .AddTooarkMediaImage(options => options.MemoryLimitMegabytes = memoria)
        .BuildServiceProvider();
      _ = provedor.GetRequiredService<IImageProcessor>();
    }

    // Assert
    Assert.Equal(0UL, ResourceLimits.Disk);
    Assert.Equal(MagickEnvironment.ListLength, ResourceLimits.ListLength);
    Assert.True(ResourceLimits.Memory >= 1_024UL * 1024 * 1024);
    Assert.True(ResourceLimits.Width >= 16_384UL);
    Assert.True(ResourceLimits.Area >= 50_000_000UL);
    Assert.True(ResourceLimits.Time >= 60UL);
  }
}
