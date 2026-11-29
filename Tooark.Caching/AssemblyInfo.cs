using System.Runtime.CompilerServices;

// Permite ao projeto de testes exercitar o motor, a montagem das chaves e o filtro de Bloom sem passar pela API pública
[assembly: InternalsVisibleTo("Tooark.Tests")]
