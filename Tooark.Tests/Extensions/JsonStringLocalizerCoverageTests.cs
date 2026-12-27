using System.Text.Json;
using Tooark.Extensions;
using Tooark.Utils;

namespace Tooark.Tests.Extensions;

/// <summary>
/// Testes de cobertura das traduções e do comportamento do localizador entre idiomas.
/// </summary>
[Collection("CultureSensitive")]
public class JsonStringLocalizerCoverageTests
{
  // Idiomas distribuídos com o pacote
  private static readonly string[] Idiomas = ["en-US", "pt-BR", "es-ES"];

  // Constrói o localizador
  private static JsonStringLocalizerExtension Localizador() => new();

  // Lê o arquivo de recurso do idioma embutido no assembly, que é o que o consumidor recebe
  private static Dictionary<string, string> Recurso(string idioma)
  {
    using var conteudo = RecursoEmbutido(idioma)
      ?? throw new InvalidOperationException($"O idioma {idioma} não está embutido no assembly.");

    using var leitor = new StreamReader(conteudo);
    using var documento = JsonDocument.Parse(leitor.ReadToEnd());

    return documento.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!);
  }

  // Abre o recurso embutido do idioma, ou devolve nulo quando ele não é distribuído
  private static Stream? RecursoEmbutido(string idioma)
  {
    var assembly = typeof(JsonStringLocalizerExtension).Assembly;

    return assembly.GetManifestResourceStream(
      $"{assembly.GetName().Name}.Resources.{idioma}.default.json");
  }

  public JsonStringLocalizerCoverageTests()
  {
    // Define a instância da linguagem como a implementação padrão
    Language.Instance = new Language.LanguageImplementation();
  }

  // Testa se os três idiomas distribuídos têm exatamente o mesmo conjunto de chaves
  [Fact]
  public void Resources_ShouldHaveTheSameKeysInEveryLanguage()
  {
    // Arrange
    var referencia = Recurso("en-US").Keys.OrderBy(k => k).ToList();

    // Act & Assert
    foreach (var idioma in Idiomas)
    {
      Assert.Equal(referencia, Recurso(idioma).Keys.OrderBy(k => k).ToList());
    }
  }

  // Testa se o pt-PT deixou de ser distribuído
  [Fact]
  public void Resources_ShouldNotShipRemovedLanguages()
  {
    // Act & Assert
    Assert.Null(RecursoEmbutido("pt-PT"));
  }

  // Testa se nenhum idioma tem texto vazio
  [Fact]
  public void Resources_ShouldNotHaveEmptyText()
  {
    // Act & Assert
    foreach (var idioma in Idiomas)
    {
      var vazias = Recurso(idioma).Where(par => string.IsNullOrWhiteSpace(par.Value)).Select(par => par.Key);

      Assert.Empty(vazias);
    }
  }

  // Testa se os marcadores de parâmetro são os mesmos nos três idiomas
  [Fact]
  public void Resources_ShouldUseTheSamePlaceholdersInEveryLanguage()
  {
    // Arrange
    var referencia = Recurso("en-US");
    var divergentes = new List<string>();

    // Act
    foreach (var idioma in Idiomas.Where(i => i != "en-US"))
    {
      foreach (var (chave, texto) in Recurso(idioma))
      {
        // Conta os marcadores {0}, {1} e {2} de cada texto
        for (int indice = 0; indice < 3; indice++)
        {
          var marcador = $"{{{indice}}}";

          if (referencia[chave].Contains(marcador) != texto.Contains(marcador))
          {
            divergentes.Add($"{idioma}:{chave}:{marcador}");
          }
        }
      }
    }

    // Assert
    Assert.Empty(divergentes);
  }

  // Testa se as chaves emitidas pelos pacotes têm tradução nos três idiomas
  [Theory]
  [InlineData("Field.Required;Email")]
  [InlineData("Field.Invalid;Documento")]
  [InlineData("Validation.IsNotNullOrEmpty;Nome")]
  [InlineData("Validation.IsBetween;Idade;18;65")]
  [InlineData("Options.Jwt.SecretTooShort;32")]
  [InlineData("Options.Jwt.ExpirationTimeInvalid;0")]
  [InlineData("Options.Jwt.PrivateKey.InvalidFormat")]
  [InlineData("Options.Jwt.PublicKey.InvalidFormat")]
  [InlineData("Handler.NotFound;MinhaRequisicao")]
  [InlineData("Attributes.DocumentTypeUnknown;CPFF")]
  [InlineData("Attributes.LinkVideoNoProvider;Video")]
  [InlineData("File.SizeExceeded;5242880")]
  [InlineData("Exceptions.MessageNullEmpty")]
  [InlineData("Notifications.NotificationNull")]
  [InlineData("UnitOfWork.CommandOverlap;Pedidos.CriarPedido")]
  [InlineData("UnitOfWork.StrategyNotSupported;Desconhecida")]
  [InlineData("Cryptography.InvalidCipherText")]
  [InlineData("Options.Otlp.Endpoint.Invalid")]
  [InlineData("Options.OpenId.Entra.MultiTenantRequiresValidIssuers;organizations")]
  [InlineData("Options.OpenId.ClientSecretNotConfigured")]
  [InlineData("OpenId.HostedDomain.Invalid")]
  [InlineData("OpenId.Entra.SigningKey.Invalid")]
  [InlineData("Options.DataProtection.KeyLifetimeTooShort;7")]
  [InlineData("Options.DataProtection.CertificateNotFound;/certs/dataprotection.pfx")]
  [InlineData("Options.DataProtection.KeyStorageNotConfigured")]
  [InlineData("Options.DataProtection.KeyCallbacksIncomplete")]
  [InlineData("Options.DataProtection.KeyStorageAmbiguous")]
  [InlineData("Options.Sanitizers.SchemeInvalid;java script")]
  [InlineData("Options.Sanitizers.SchemeNotAllowed;javascript")]
  [InlineData("Options.Sanitizers.Html.TagNotAllowed;script")]
  [InlineData("Options.Sanitizers.Html.AttributeNotAllowed;onclick")]
  [InlineData("Options.Sanitizers.Html.TagRequiresSafeModeOff;iframe")]
  [InlineData("Options.Sanitizers.Html.AttributeRequiresSafeModeOff;srcdoc")]
  [InlineData("Options.Sanitizers.Html.ClassWildcardNotAlone")]
  [InlineData("Options.Sanitizers.Html.ItemEmpty;AllowedClasses")]
  [InlineData("Options.Sanitizers.Url.ItemEmpty;AllowedSchemes")]
  [InlineData("Storage.KeyRequired")]
  [InlineData("Storage.KeyTooLong;1024")]
  [InlineData("Storage.BucketNotConfigured")]
  [InlineData("Storage.SignedUrlExpirationInvalid;10080")]
  [InlineData("Storage.ObjectNotFound")]
  [InlineData("Storage.BucketNotFound")]
  [InlineData("Storage.AccessDenied")]
  [InlineData("Storage.OperationFailed")]
  [InlineData("Storage.SigningNotSupported")]
  [InlineData("Storage.CacheControlInvalid")]
  [InlineData("Storage.ContentTypeInvalid")]
  [InlineData("Storage.DownloadFailed")]
  [InlineData("Storage.UploadFormKeyInvalid")]
  [InlineData("Storage.UploadIdInvalid")]
  [InlineData("Storage.UploadIncomplete")]
  [InlineData("Storage.UploadNotFound")]
  [InlineData("Storage.UploadOriginInvalid")]
  [InlineData("Storage.UploadPartsInvalid")]
  [InlineData("Storage.UploadSizeInvalid;5120")]
  [InlineData("Storage.UploadSizeMismatch")]
  [InlineData("Options.Storage.SignedUrlExpirationInvalid;10080")]
  [InlineData("Options.Storage.CacheControlInvalid")]
  [InlineData("Options.Storage.MaxUploadSizeInvalid;5242880")]
  [InlineData("Options.Storage.UploadPartSizeInvalid;5;1024")]
  [InlineData("Options.Storage.UploadSessionExpirationInvalid;10080")]
  [InlineData("Options.Storage.Aws.CredentialsIncomplete")]
  [InlineData("Options.Storage.Aws.ServiceUrlInvalid;localhost:9000")]
  [InlineData("Options.Storage.Gcp.CredentialsAmbiguous")]
  [InlineData("Options.Storage.Gcp.CredentialsNotFound;/chaves/gcp.json")]
  [InlineData("Options.Storage.Gcp.CredentialsInvalid")]
  [InlineData("Options.Storage.Gcp.CredentialsUnavailable")]
  [InlineData("Secrets.LoadFailed;AWS")]
  [InlineData("Secrets.NameRequired")]
  [InlineData("Secrets.NameInvalid")]
  [InlineData("Secrets.FieldRequired")]
  [InlineData("Secrets.NotJsonObject;arkuest/prod")]
  [InlineData("Secrets.AccessDenied")]
  [InlineData("Secrets.OperationFailed")]
  [InlineData("Secrets.Vault.LoginFailed")]
  [InlineData("Secrets.Vault.KubernetesTokenNotFound;/var/run/secrets/token")]
  [InlineData("Options.Secrets.CacheMinutesInvalid")]
  [InlineData("Options.Secrets.SourceNotConfigured")]
  [InlineData("Options.Secrets.Aws.ServiceUrlInvalid;localhost:4566")]
  [InlineData("Options.Secrets.Gcp.ProjectIdNotConfigured")]
  [InlineData("Options.Secrets.Gcp.CredentialsUnavailable")]
  [InlineData("Options.Secrets.Vault.AddressNotConfigured")]
  [InlineData("Options.Secrets.Vault.AddressInvalid;cofre:8200")]
  [InlineData("Options.Secrets.Vault.AuthMethodInvalid;Ldap")]
  [InlineData("Options.Secrets.Vault.TokenNotConfigured")]
  [InlineData("Options.Secrets.Vault.AppRoleNotConfigured")]
  [InlineData("Options.Secrets.Vault.KubernetesRoleNotConfigured")]
  [InlineData("Invalid.Parameter;null")]
  [InlineData("Record.Deleted")]
  [InlineData("Entities.Conventions.SoftDeletePropertyNotMapped;Invoice")]
  [InlineData("Entities.Conventions.TenantAnonymousFilter;Project")]
  [InlineData("Entities.Conventions.TenantContextRequired;Project")]
  [InlineData("Entities.Conventions.TenantPropertyNotMapped;Project")]
  [InlineData("Entities.Conventions.TenantRootNotSupported;Boat;Vehicle")]
  [InlineData("Entities.SoftDelete.PropertyNotMapped;Invoice")]
  [InlineData("Entities.Tenant.Changed;Project")]
  [InlineData("Entities.Tenant.Mismatch;Project")]
  [InlineData("Entities.Tenant.NotResolved;Project")]
  [InlineData("Entities.Tenant.ProviderNotResolved")]
  [InlineData("Options.Tenant.ClaimTypeRequired")]
  [InlineData("Tenant.ResolutionNotRegistered")]
  [InlineData("Cache.BloomFilter.ResultRequired")]
  [InlineData("Cache.Entry.DurationInvalid")]
  [InlineData("Cache.Entry.NegativeDurationInvalid")]
  [InlineData("Cache.Factory.ResultInvalid")]
  [InlineData("Cache.KeyRequired")]
  [InlineData("Cache.ScopeNotSupported;9")]
  [InlineData("Cache.TagRequired")]
  [InlineData("Cache.Tenant.NotResolved")]
  [InlineData("Cache.TypeMismatch;produto:1")]
  [InlineData("Options.Cache.Bloom.ExpectedItemsInvalid;1;100000000")]
  [InlineData("Options.Cache.Bloom.FalsePositiveRateInvalid;0.0001;0.5")]
  [InlineData("Options.Cache.DefaultDurationInvalid;1;31536000")]
  [InlineData("Options.Cache.DefaultDurationRequired")]
  [InlineData("Options.Cache.EagerRefreshThresholdInvalid")]
  [InlineData("Options.Cache.FailSafe.MaxStaleInvalid;1;604800")]
  [InlineData("Options.Cache.FailSafe.ThrottleInvalid;1;3600")]
  [InlineData("Options.Cache.JitterRatioInvalid")]
  [InlineData("Options.Cache.NegativeDurationInvalid;1;86400")]
  [InlineData("Cache.NotRegistered;AddTooarkCacheDistributed")]
  [InlineData("Options.Cache.Distributed.CircuitBreakerInvalid;0;3600")]
  [InlineData("Options.Cache.Distributed.ConnectionStringInvalid")]
  [InlineData("Options.Cache.Distributed.ConnectionStringRequired")]
  [InlineData("Options.Cache.Distributed.InstanceNameInvalid;pedidos prod")]
  [InlineData("Options.Cache.Distributed.InstanceNameRequired")]
  [InlineData("Options.Cache.Distributed.LockTimeoutInvalid;100;60000")]
  [InlineData("Options.Cache.Distributed.TimeoutInvalid;100;60000")]
  [InlineData("Cache.NotRegistered;AddTooarkMediatorCaching")]
  [InlineData("Mediator.Caching.RegisteredAfterUnitOfWork")]
  [InlineData("PasswordHash.PasswordInvalid")]
  [InlineData("Media.Image.AnimatedNotAllowed")]
  [InlineData("Media.Image.DimensionsExceeded;40;30;32;16384")]
  [InlineData("Media.Image.Empty")]
  [InlineData("Media.Image.FormatNotAllowed;Svg")]
  [InlineData("Media.Image.InitializationFailed")]
  [InlineData("Media.Image.Invalid")]
  [InlineData("Media.Image.PixelsExceeded;1200;1000")]
  [InlineData("Media.Image.PolicyNotApplied")]
  [InlineData("Media.Image.ProcessingFailed")]
  [InlineData("Media.Image.ResourceLimitExceeded")]
  [InlineData("Media.Image.VariantFitInvalid;thumb")]
  [InlineData("Media.Image.VariantFormatInvalid;thumb")]
  [InlineData("Media.Image.VariantNameDuplicate;thumb")]
  [InlineData("Media.Image.VariantNameInvalid")]
  [InlineData("Media.Image.VariantQualityInvalid;thumb")]
  [InlineData("Media.Image.VariantSizeInvalid;thumb;16384")]
  [InlineData("Media.Image.VariantSizeRequired;thumb")]
  [InlineData("Media.Image.VariantsRequired")]
  [InlineData("Media.Image.VariantsTooMany;16")]
  [InlineData("Options.Media.Image.FormatNotSupported;Bmp")]
  [InlineData("Options.Media.Image.FormatsRequired")]
  [InlineData("Options.Media.Image.ValueInvalid;MaxWidth;1;65535")]
  [InlineData("Media.Video.BinaryNotFound;ffmpeg")]
  [InlineData("Media.Video.CodecNotAllowed;ffv1")]
  [InlineData("Media.Video.DimensionsExceeded;4096;2160;3840;2160")]
  [InlineData("Media.Video.DurationExceeded;1900;1800")]
  [InlineData("Media.Video.Empty")]
  [InlineData("Media.Video.EncoderNotAvailable;libwebp")]
  [InlineData("Media.Video.FilterNotAvailable;zscale")]
  [InlineData("Media.Video.FormatNotAllowed;Avi")]
  [InlineData("Media.Video.InputNotFound")]
  [InlineData("Media.Video.Invalid")]
  [InlineData("Media.Video.NoVideoStream")]
  [InlineData("Media.Video.OutputDirectoryNotEmpty")]
  [InlineData("Media.Video.OutputRequired")]
  [InlineData("Media.Video.PathInvalid")]
  [InlineData("Media.Video.PosterInvalid")]
  [InlineData("Media.Video.ProcessingFailed")]
  [InlineData("Media.Video.ResolutionInvalid;100;144;4320")]
  [InlineData("Media.Video.ResolutionsRequired")]
  [InlineData("Media.Video.ResolutionsTooMany;8")]
  [InlineData("Media.Video.Timeout;7200")]
  [InlineData("Options.Media.Video.CodecNotSupported;wmv")]
  [InlineData("Options.Media.Video.CodecsRequired;AllowedVideoCodecs")]
  [InlineData("Options.Media.Video.ContainerNotSupported;avi")]
  [InlineData("Options.Media.Video.ContainersRequired")]
  [InlineData("Options.Media.Video.PathInvalid;FFmpegPath")]
  [InlineData("Options.Media.Video.PresetNotSupported;rapido")]
  [InlineData("Options.Media.Video.ValueInvalid;Crf;16;35")]
  public void LocalizedString_ShouldBeTranslatedInEveryLanguage(string chave)
  {
    // Act & Assert
    foreach (var idioma in Idiomas)
    {
      Language.SetCulture(idioma);
      var resultado = Localizador()[chave];

      // A chave existe, então não pode ser reportada como ausente nem devolver a si mesma
      Assert.False(resultado.ResourceNotFound, $"{idioma}: {chave}");
      Assert.NotEqual(chave, resultado.Value);
      Assert.DoesNotContain("{0}", resultado.Value, StringComparison.Ordinal);
    }
  }

  // Testa se o idioma sem arquivo próprio não fixa os parâmetros da primeira consulta
  [Fact]
  public void LocalizedString_FallbackShouldNotCacheFormattedText()
  {
    // Arrange
    Language.SetCulture("ja-JP");
    var localizador = Localizador();

    // Act
    var primeiro = localizador["Field.Required;Email"].Value;
    var segundo = localizador["Field.Required;Nome"].Value;
    var terceiro = localizador["Field.Required;Senha"].Value;

    // Assert
    Assert.Contains("Email", primeiro, StringComparison.Ordinal);
    Assert.Contains("Nome", segundo, StringComparison.Ordinal);
    Assert.Contains("Senha", terceiro, StringComparison.Ordinal);
  }

  // Testa se o mesmo vale para instâncias diferentes, já que as traduções são compartilhadas
  [Fact]
  public void LocalizedString_FallbackShouldNotLeakBetweenInstances()
  {
    // Arrange
    Language.SetCulture("ko-KR");

    // Act
    var primeiro = new JsonStringLocalizerExtension()["Field.Invalid;Email"].Value;
    var segundo = new JsonStringLocalizerExtension()["Field.Invalid;Cpf"].Value;

    // Assert
    Assert.Contains("Email", primeiro, StringComparison.Ordinal);
    Assert.Contains("Cpf", segundo, StringComparison.Ordinal);
  }

  // Testa se a chave inexistente é sinalizada, mantendo os parâmetros no nome
  [Fact]
  public void LocalizedString_ShouldFlagMissingKey()
  {
    // Arrange
    Language.SetCulture("pt-BR");

    // Act
    var resultado = Localizador()["ChaveInexistente;Parametro"];

    // Assert
    Assert.True(resultado.ResourceNotFound);
    Assert.Equal("ChaveInexistente;Parametro", resultado.Value);
    Assert.Equal("ChaveInexistente;Parametro", resultado.Name);
  }

  // Testa se um texto que não é chave do Tooark chega inteiro, sem truncar no ponto e vírgula
  [Fact]
  public void LocalizedString_ShouldNotTruncateForeignText()
  {
    // Arrange: mensagem no formato que o model binding do ASP.NET Core produz
    Language.SetCulture("pt-BR");
    var mensagem = "The value 'a;b' is not valid for Idade.";

    // Act
    var resultado = Localizador()[mensagem];

    // Assert
    Assert.True(resultado.ResourceNotFound);
    Assert.Equal(mensagem, resultado.Value);
  }

  // Testa se a chave existente não é sinalizada como ausente
  [Fact]
  [Trait("Category", "Icu")]
  public void LocalizedString_ShouldNotFlagExistingKey()
  {
    // Arrange
    Language.SetCulture("pt-BR");

    // Act
    var resultado = Localizador()["NotFound"];

    // Assert
    Assert.False(resultado.ResourceNotFound);
    Assert.Equal("Não encontrado", resultado.Value);
  }

  // Testa se o idioma removido passou a cair na cultura padrão
  [Fact]
  public void LocalizedString_RemovedLanguageShouldFallBackToDefault()
  {
    // Arrange
    Language.SetCulture("pt-PT");

    // Act
    var resultado = Localizador()["NotFound"];

    // Assert
    Assert.Equal("Not found", resultado.Value);
    Assert.False(resultado.ResourceNotFound);
  }
}
