using Microsoft.Extensions.DependencyInjection;

namespace Tooark.Securities.Internal;

/// <summary>
/// Marcador do registro feito por <c>AddTooarkCryptography</c>: o modo (chave única ou chaves identificadas) e os
/// descritores que o próprio pacote acrescentou.
/// </summary>
/// <remarks>
/// Uma chamada seguinte no mesmo modo não repete o registro. Uma chamada seguinte no outro modo troca só os
/// descritores guardados aqui, e não os que a aplicação registrou antes.
/// </remarks>
/// <param name="keyed">Indica se o registro é o das chaves identificadas.</param>
/// <param name="descriptors">Descritores acrescentados pelo pacote nesse registro.</param>
internal sealed class CryptographyRegistrationMarker(bool keyed, IReadOnlyList<ServiceDescriptor> descriptors)
{
  /// <summary>
  /// Indica se o registro é o das chaves identificadas.
  /// </summary>
  public bool Keyed { get; } = keyed;

  /// <summary>
  /// Descritores acrescentados pelo pacote nesse registro.
  /// </summary>
  public IReadOnlyList<ServiceDescriptor> Descriptors { get; } = descriptors;
}
