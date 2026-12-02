namespace DemoMcpRag.Tests;

/// <summary>
/// Pruebas del mapeo de la unión <see cref="HandleResult"/> a texto.
/// La exhaustividad del switch se verifica en tiempo de compilación:
/// CS8509 está configurado como error en el proyecto principal, así que
/// añadir un caso a la unión sin cubrirlo aquí (o en el servidor) rompe
/// la compilación.
/// </summary>
public sealed class OutcomeTests
{
    [Fact]
    public void Procesado_MuestraPasajesConFuenteYPuntaje()
    {
        var pasajes = new List<Pasaje>
        {
            new("Texto del pasaje.", "rag-conceptos.md", 0.72),
        };
        HandleResult resultado = new Procesado(pasajes);

        string texto = resultado.ToText();

        Assert.Contains("rag-conceptos.md", texto);
        Assert.Contains("0.72", texto);
        Assert.Contains("Texto del pasaje.", texto);
    }

    [Fact]
    public void Reintentar_IndicaQueSePuedeReintentar()
    {
        HandleResult resultado = new Reintentar("El motor de Python falló.");

        string texto = resultado.ToText();

        Assert.StartsWith("REINTENTAR:", texto);
        Assert.Contains("El motor de Python falló.", texto);
    }

    [Fact]
    public void Descartar_IndicaQueNoValeLaPenaReintentar()
    {
        HandleResult resultado = new Descartar("La pregunta está vacía.");

        string texto = resultado.ToText();

        Assert.StartsWith("DESCARTADO:", texto);
        Assert.Contains("La pregunta está vacía.", texto);
    }
}
