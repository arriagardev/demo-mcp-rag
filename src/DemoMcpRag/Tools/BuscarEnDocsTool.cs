using ModelContextProtocol.Server;
using System.ComponentModel;

namespace DemoMcpRag;

/// <summary>
/// Herramienta MCP <c>buscar_en_docs</c>: expone el RAG local como una
/// función que un agente de IA puede invocar (tool calling / function
/// calling) con el contrato estándar del Model Context Protocol.
/// </summary>
[McpServerToolType]
public sealed class BuscarEnDocsTool
{
    private readonly PythonRagBridge _rag;

    public BuscarEnDocsTool(PythonRagBridge rag)
    {
        _rag = rag;
    }

    [McpServerTool(Name = "buscar_en_docs")]
    [Description(
        "Busca pasajes relevantes en los documentos locales del proyecto " +
        "(RAG: conceptos de RAG, protocolo MCP, Python.NET y evaluación de " +
        "LLMs). Devuelve los pasajes con su fuente y su puntaje de similitud. " +
        "Usa esta herramienta cuando la pregunta trate sobre esos temas.")]
    public string BuscarEnDocs(
        [Description("Pregunta en lenguaje natural, por ejemplo: ¿qué es RAG?")]
        string pregunta,
        [Description("Número máximo de pasajes a devolver (por defecto 3).")]
        int topK = 3)
    {
        HandleResult resultado = _rag.Buscar(pregunta, topK);
        return resultado.ToText();
    }
}
