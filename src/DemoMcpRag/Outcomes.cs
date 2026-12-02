namespace DemoMcpRag;

/// <summary>
/// Casos de la unión <see cref="HandleResult"/>: cada uno es un record
/// independiente; la unión es el conjunto cerrado de los tres.
/// </summary>
public sealed record Procesado(IReadOnlyList<Pasaje> Pasajes);

/// <summary>Fallo transitorio: quien llama puede reintentar.</summary>
public sealed record Reintentar(string Motivo);

/// <summary>
/// La petición no es atendible (pregunta vacía o sin pasajes relevantes):
/// reintentar no ayudaría, es un dead letter.
/// </summary>
public sealed record Descartar(string Motivo);

/// <summary>
/// Unión discriminada de C# 15 que modela el resultado de una llamada a
/// la herramienta <c>buscar_en_docs</c>.
///
/// El compilador obliga a cubrir los tres casos: cualquier
/// <c>switch</c> sobre <see cref="HandleResult"/> sin un brazo para alguno
/// de ellos produce el error CS8509 (configurado como error en el .csproj),
/// así que añadir un cuarto caso en el futuro romperá la compilación hasta
/// que todos los consumidores lo manejen. No hace falta brazo
/// <c>default</c>.
///
/// Semántica de cada caso:
///   - <see cref="Procesado"/>: la búsqueda terminó y hay pasajes relevantes.
///   - <see cref="Reintentar"/>: fallo transitorio (p. ej. el motor de
///     Python no respondió o el modelo no cargó).
///   - <see cref="Descartar"/>: la petición no es atendible.
/// </summary>
public union HandleResult(Procesado, Reintentar, Descartar)
{
    /// <summary>
    /// Traduce el resultado al texto que el servidor MCP devuelve al
    /// asistente. El <c>switch</c> es exhaustivo a propósito: no tiene
    /// brazo <c>default</c>, así que el compilador (CS8509 como error)
    /// garantiza que ningún caso quede sin cubrir.
    /// </summary>
    public string ToText() => this switch
    {
        Procesado p => FormatearPasajes(p.Pasajes),
        Reintentar r => $"REINTENTAR: {r.Motivo}",
        Descartar d => $"DESCARTADO: {d.Motivo}",
    };

    private static string FormatearPasajes(IReadOnlyList<Pasaje> pasajes)
    {
        var lineas = pasajes.Select(p =>
            $"- [{p.Fuente} · similitud {p.Puntaje:0.00}]\n  {p.Texto}");
        return "Pasajes relevantes:\n" + string.Join("\n", lineas);
    }
}
