using System.Text.Json;
using System.Text.Json.Serialization;
using Tooark.Storage.Dtos;
using Tooark.Storage.Enums;

namespace Tooark.Tests.Storage;

/// <summary>
/// Testes do JSON que a API troca com o navegador no upload direto.
/// </summary>
public class DirectUploadJsonTests
{
  // Opções do ASP.NET Core para JSON: nomes em camelCase e leitura sem diferenciar maiúsculas
  private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

  // Sessão de exemplo no modo informado
  private static DirectUploadSessionDto Sessao(EDirectUploadMode modo) => new()
  {
    Bucket = "tooark",
    Key = "videos/a.mp4",
    Mode = modo,
    UploadId = "upload-1",
    Size = 10,
    ContentType = "video/mp4",
    PartSize = 5,
    Parts = modo == EDirectUploadMode.Parts
      ? [new DirectUploadPartDto { PartNumber = 1, Offset = 0, Size = 5, Url = new Uri("https://s3/parte-1") }]
      : [],
    SessionUri = modo == EDirectUploadMode.Resumable ? new Uri("https://storage.googleapis.com/upload?upload_id=1") : null,
    ExpiresAt = new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero)
  };

  // Testa se o modo sai pelo nome, com e sem política de nomes
  [Theory]
  [InlineData(EDirectUploadMode.Parts, "\"Parts\"")]
  [InlineData(EDirectUploadMode.Resumable, "\"Resumable\"")]
  public void Mode_ShouldSerializeByName(EDirectUploadMode modo, string esperado)
  {
    // Act
    var padrao = JsonSerializer.Serialize(modo);
    var web = JsonSerializer.Serialize(modo, Web);

    // Assert
    Assert.Equal(esperado, padrao);
    Assert.Equal(esperado, web);
    Assert.Equal(modo, JsonSerializer.Deserialize<EDirectUploadMode>(esperado, Web));
  }

  // Testa se um conversor de enum das opções vale no lugar do conversor do tipo
  [Fact]
  public void Mode_ShouldFollowConverterRegisteredInOptions()
  {
    // Arrange
    var opcoes = new JsonSerializerOptions(JsonSerializerDefaults.Web);
    opcoes.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));

    // Act
    var json = JsonSerializer.Serialize(EDirectUploadMode.Parts, opcoes);

    // Assert
    Assert.Equal("\"parts\"", json);
  }

  // Testa se a sessão sai com os nomes que o esboço do navegador usa
  [Theory]
  [InlineData(EDirectUploadMode.Parts)]
  [InlineData(EDirectUploadMode.Resumable)]
  public void Session_ShouldSerializeWithBrowserNames(EDirectUploadMode modo)
  {
    // Act
    using var json = JsonDocument.Parse(JsonSerializer.Serialize(Sessao(modo), Web));
    var raiz = json.RootElement;

    // Assert
    Assert.Equal(modo.ToString(), raiz.GetProperty("mode").GetString());
    Assert.Equal("videos/a.mp4", raiz.GetProperty("key").GetString());
    Assert.Equal("upload-1", raiz.GetProperty("uploadId").GetString());
    Assert.Equal(5, raiz.GetProperty("partSize").GetInt64());
    Assert.True(raiz.TryGetProperty("sessionUri", out _));
    Assert.True(raiz.TryGetProperty("expiresAt", out _));

    if (modo == EDirectUploadMode.Parts)
    {
      var parte = raiz.GetProperty("parts")[0];
      Assert.Equal(1, parte.GetProperty("partNumber").GetInt32());
      Assert.Equal(0, parte.GetProperty("offset").GetInt64());
      Assert.Equal(5, parte.GetProperty("size").GetInt64());
      Assert.Equal("https://s3/parte-1", parte.GetProperty("url").GetString());
    }
    else
    {
      Assert.Equal(0, raiz.GetProperty("parts").GetArrayLength());
      Assert.StartsWith("https://storage.googleapis.com/", raiz.GetProperty("sessionUri").GetString());
    }
  }

  // Testa se as partes que o navegador devolve são lidas com os nomes do esboço
  [Fact]
  public void UploadedParts_ShouldDeserializeFromBrowserNames()
  {
    // Arrange
    const string json = """[{ "partNumber": 2, "eTag": "\"b2\"" }, { "partNumber": 1, "eTag": "a1" }]""";

    // Act
    var partes = JsonSerializer.Deserialize<List<UploadedPartDto>>(json, Web)!;

    // Assert
    Assert.Equal([2, 1], partes.Select(p => p.PartNumber));
    Assert.Equal(["\"b2\"", "a1"], partes.Select(p => p.ETag));
  }

  // Testa se os campos do formulário saem com os nomes do provedor, sem trocar para camelCase
  [Fact]
  public void UploadForm_ShouldKeepFieldNames()
  {
    // Arrange
    var formulario = new UploadFormDto
    {
      Url = new Uri("https://storage.googleapis.com/tooark/"),
      Fields = new Dictionary<string, string> { ["Content-Type"] = "image/png", ["x-goog-signature"] = "abc" },
      MaxSize = 10,
      ExpiresAt = DateTimeOffset.UnixEpoch
    };

    // Act
    using var json = JsonDocument.Parse(JsonSerializer.Serialize(formulario, Web));
    var campos = json.RootElement.GetProperty("fields");

    // Assert
    Assert.Equal("image/png", campos.GetProperty("Content-Type").GetString());
    Assert.Equal("abc", campos.GetProperty("x-goog-signature").GetString());
    Assert.Equal("https://storage.googleapis.com/tooark/", json.RootElement.GetProperty("url").GetString());
  }
}
