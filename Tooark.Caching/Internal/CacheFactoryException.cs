namespace Tooark.Caching.Internal;

/// <summary>
/// Embrulha a falha do factory da aplicação enquanto ela atravessa o motor.
/// </summary>
/// <remarks>
/// O motor trata qualquer exceção do factory como falha da origem, e é isso que liga o fail-safe. O embrulho separa a
/// falha do factory das exceções do próprio motor (um <see cref="InvalidCastException"/> quando a chave guarda outro
/// tipo, por exemplo): ao sair do motor, a exceção original é relançada como foi lançada, e nunca chega a quem chamou
/// embrulhada.
/// </remarks>
/// <param name="inner">A exceção lançada pelo factory.</param>
internal sealed class CacheFactoryException(Exception inner) : Exception(inner.Message, inner);
