using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tooark.ValueObjects.Serialization;

/// <summary>
/// Conversor do <see cref="Password"/> para o System.Text.Json: grava a máscara, e nunca a senha.
/// </summary>
/// <remarks>
/// <para>
/// Na gravação, sai o mesmo texto do <see cref="Password.ToString"/>: <see cref="Password.Mask"/> quando há senha, e
/// texto vazio na senha inválida. Uma resposta da API, uma mensagem numa fila ou um log com o objeto serializado não
/// levam a senha.
/// </para>
/// <para>
/// Na leitura, um texto vira um <see cref="Password"/> com os critérios padrão de complexidade, como a conversão
/// implícita de <see cref="string"/>: um DTO de entrada pode receber a senha. A máscara lida de volta não é uma senha
/// válida pelos critérios padrão. Outro tipo de valor no JSON lança <see cref="JsonException"/>.
/// </para>
/// </remarks>
internal sealed class PasswordJsonConverter : JsonConverter<Password>
{
  /// <inheritdoc />
  public override Password Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
  {
    if (reader.TokenType != JsonTokenType.String)
    {
      throw new JsonException("A password must be a JSON string.");
    }

    return new Password(reader.GetString());
  }

  /// <inheritdoc />
  public override void Write(Utf8JsonWriter writer, Password value, JsonSerializerOptions options)
  {
    writer.WriteStringValue(value.ToString());
  }
}
