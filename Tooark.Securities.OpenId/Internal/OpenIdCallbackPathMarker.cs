namespace Tooark.Securities.OpenId.Internal;

/// <summary>
/// Marcador de um caminho de retorno já atendido por um provedor registrado por este pacote.
/// </summary>
/// <param name="Path">Caminho de retorno.</param>
/// <param name="Scheme">Esquema do provedor que atende o caminho.</param>
internal sealed record OpenIdCallbackPathMarker(string Path, string Scheme);
