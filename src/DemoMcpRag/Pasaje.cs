using System.Text.Json.Serialization;

namespace DemoMcpRag;

/// <summary>
/// Un pasaje recuperado por el RAG de Python, con su fuente y su puntaje
/// de relevancia (0.0 a 1.0, híbrido: similitud coseno + coincidencia de
/// términos). Los nombres de propiedad coinciden con el JSON que devuelve
/// <c>rag.buscar_json</c> en python/rag.py.
/// </summary>
public sealed record Pasaje(
    [property: JsonPropertyName("texto")] string Texto,
    [property: JsonPropertyName("fuente")] string Fuente,
    [property: JsonPropertyName("puntaje")] double Puntaje);
