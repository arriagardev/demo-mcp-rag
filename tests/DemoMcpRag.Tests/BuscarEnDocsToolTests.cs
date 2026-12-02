namespace DemoMcpRag.Tests;

/// <summary>
/// Pruebas de la herramienta <c>buscar_en_docs</c> de punta a punta:
/// .NET -> Python.NET -> rag.py -> embeddings locales.
///
/// La primera prueba no toca Python (pregunta vacía -> Descartar).
/// Las pruebas de integración necesitan Python 3.12 con el venv del repo
/// (<c>.venv</c>) y descargan el modelo de embeddings (~90 MB) la primera
/// vez; si Python no está disponible, el puente devuelve Reintentar con el
/// motivo y la prueba falla explicando qué falta.
/// </summary>
public sealed class BuscarEnDocsToolTests
{
    [Fact]
    public void PreguntaVacia_DevuelveDescartar_SinLlamarAPython()
    {
        var tool = new BuscarEnDocsTool(new PythonRagBridge());

        string texto = tool.BuscarEnDocs("   ");

        Assert.StartsWith("DESCARTADO:", texto);
    }

    [Fact]
    public void PreguntaSobreRag_DevuelveProcesadoConPasajes()
    {
        var puente = new PythonRagBridge();

        HandleResult resultado = puente.Buscar("¿qué es RAG?", topK: 3);

        Procesado procesado = resultado switch
        {
            Procesado p => p,
            _ => throw new InvalidOperationException(
                $"Se esperaba Procesado, llegó: {resultado.ToText()}"),
        };
        Assert.NotEmpty(procesado.Pasajes);
        Assert.Contains(procesado.Pasajes, p => p.Fuente == "rag-conceptos.md");
        Assert.All(procesado.Pasajes, p => Assert.InRange(p.Puntaje, 0.0, 1.0));
    }

    [Fact]
    public void Tool_DevuelveTextoConPasajesYCitaLaFuente()
    {
        var tool = new BuscarEnDocsTool(new PythonRagBridge());

        string texto = tool.BuscarEnDocs("¿qué es el protocolo MCP?");

        Assert.Contains("Pasajes relevantes:", texto);
        Assert.Contains("mcp-protocolo.md", texto);
    }

    [Fact]
    public void PreguntaSinRelacion_DevuelveDescartar()
    {
        var puente = new PythonRagBridge();

        // Nada en los documentos habla de cocina; ningún pasaje debe
        // superar el umbral de relevancia.
        HandleResult resultado = puente.Buscar(
            "¿cuántos gramos de harina lleva un pastel de chocolate?", topK: 3);

        Assert.True(resultado is Descartar,
            $"Se esperaba Descartar, llegó: {resultado.ToText()}");
    }
}
