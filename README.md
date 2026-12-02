# Demo: servidor MCP en .NET 11 + RAG en Python con Python.NET

Mini-proyecto de portafolio que demuestra de un solo golpe los tres huecos
que piden las vacantes de IA en remoto (por ejemplo, el rol de **Senior
Software & AI Modernization Engineer** de Goods & Services):

| Hueco de la vacante | Evidencia en este demo |
|---|---|
| **Python** | `python/rag.py`: chunking, embeddings y búsqueda por similitud reales, invocados desde C# con Python.NET |
| **RAG / búsqueda vectorial** | Pipeline completo sobre documentos propios, con pasajes citados y puntaje de similitud |
| **Tool / function calling** | Servidor MCP en .NET 11 con una herramienta real (`buscar_en_docs`) que un agente puede invocar |

## Qué hace

Un servidor MCP (Model Context Protocol) expone la herramienta
`buscar_en_docs`. Cuando un asistente la llama:

1. .NET recibe la pregunta y la pasa a Python **vía Python.NET** (el
   intérprete CPython corre embebido en el proceso .NET, sin otro proceso
   ni red).
2. `rag.py` busca en los documentos de `python/docs/` (chunking +
   embeddings locales con `sentence-transformers/all-MiniLM-L6-v2`, sin
   clave de API y sin costo) y devuelve los pasajes relevantes.
3. .NET devuelve la respuesta al asistente. El resultado de la llamada se
   modela con una **unión de C# 15** (`Procesado` / `Reintentar` /
   `Descartar`) y el compilador obliga a cubrir los tres casos: si falta
   uno, la compilación falla con CS8509 (configurado como error).

## Estructura

```
demo-mcp-rag/
├── DemoMcpRag.slnx                  # solución (formato .slnx)
├── src/DemoMcpRag/                  # servidor MCP (.NET 11)
│   ├── Program.cs                   # host MCP por stdio + registro de la tool
│   ├── Tools/BuscarEnDocsTool.cs    # herramienta MCP buscar_en_docs
│   ├── PythonRagBridge.cs           # puente .NET -> Python vía Python.NET
│   ├── Outcomes.cs                  # unión HandleResult + mapeo a texto
│   └── Pasaje.cs                    # pasaje recuperado (texto, fuente, puntaje)
├── python/
│   ├── rag.py                       # chunking + embeddings + búsqueda (CLI y módulo)
│   ├── requirements.txt
│   ├── test_rag.py                  # smoke test del RAG (stdlib, sin pytest)
│   └── docs/                        # 4 documentos .md de ejemplo
├── tests/DemoMcpRag.Tests/          # pruebas xUnit
└── README.md
```

## Requisitos

- **.NET 11 SDK** (o superior)
- **Python 3.12** (misma versión mayor/menor que espera Python.NET)
- Windows, Linux o macOS. Probado en Linux con .NET 11.0.100 y
  Python 3.12.3; en Windows la ruta de la DLL de Python se detecta
  automáticamente y el resto de pasos es idéntico.

## Cómo correrlo (Windows)

```powershell
# 1. Clonar/copiar el proyecto y entrar a la carpeta
cd demo-mcp-rag

# 2. Crear el entorno virtual e instalar las dependencias de Python
py -3.12 -m venv .venv
.venv\Scripts\Activate.ps1
pip install -r python\requirements.txt

# 3. Probar el RAG solo (la primera vez descarga el modelo de embeddings,
#    ~90 MB, gratis; después funciona totalmente offline)
python python\rag.py "¿qué es RAG?"

# 4. Compilar y probar todo el proyecto
dotnet test DemoMcpRag.slnx

# 5. Arrancar el servidor MCP (stdio: lo lanza el cliente MCP)
dotnet run --project src\DemoMcpRag
```

> Si Python.NET no encuentra `python312.dll`, define la variable de
> entorno `PYTHONNET_PYDLL` con su ruta completa, por ejemplo
> `C:\Users\tu-usuario\AppData\Local\Programs\Python\Python312\python312.dll`.

## Cómo probarlo con un cliente MCP

El servidor habla por stdio, así que cualquier cliente MCP puede
lanzarlo. Ejemplo de configuración para Claude Desktop
(`claude_desktop_config.json`):

```json
{
  "mcpServers": {
    "demo-mcp-rag": {
      "command": "dotnet",
      "args": ["run", "--project", "C:\\ruta\\a\\demo-mcp-rag\\src\\DemoMcpRag"],
      "env": {
        "DEMO_PYTHON_VENV": "C:\\ruta\\a\\demo-mcp-rag\\.venv"
      }
    }
  }
}
```

Después pregunta en el chat: *"¿qué es RAG?"* y el asistente llamará a
`buscar_en_docs` y citará los pasajes de `rag-conceptos.md`.

También se puede probar a mano con el inspector de MCP:

```powershell
npx @modelcontextprotocol/inspector dotnet run --project src\DemoMcpRag
```

## Variables de entorno (opcionales)

| Variable | Para qué |
|---|---|
| `PYTHONNET_PYDLL` | Ruta completa a la DLL de Python si no se detecta sola |
| `DEMO_RAG_PYTHON_DIR` | Carpeta con `rag.py` (por defecto se busca `python/` subiendo desde el ejecutable) |
| `DEMO_PYTHON_VENV` | Raíz del venv con `sentence-transformers` (por defecto se busca `.venv` junto a `python/`) |

## Qué mide

- **Precisión de recuperación (a ojo, con 4 docs):** pregunta
  *"¿qué es RAG?"* → primer pasaje de `rag-conceptos.md` con similitud
  > 0.5; *"¿qué es el protocolo MCP?"* → `mcp-protocolo.md`. Una pregunta
  sin relación con los docs (p. ej. una receta de cocina) no supera el
  umbral de 0.30 y se traduce en `Descartar`, no en una alucinación.
- **Siguiente paso (no incluido):** la capa de evaluación del módulo 4
  de la ruta gratuita — cachear respuestas de referencia y puntajes por
  muestra para que la medición sea estable, como hace Airbnb (ver
  `python/docs/evaluacion-llm.md`).

## Estado de verificación

- ✅ `dotnet build` pasa en Linux (.NET 11.0.100, Python 3.12.3,
  sentence-transformers 6.3.0, torch 2.15): 0 advertencias, 0 errores.
- ✅ Las 7 pruebas pasan en Linux (3 de `OutcomeTests` + 4 de
  `BuscarEnDocsToolTests`, incluidas 3 de integración de punta a punta
  .NET → Python.NET → `rag.py` → embeddings locales). Se verificaron con
  un ejecutor manual (`dotnet` corriendo los métodos `[Fact]` por
  reflexión) porque el testhost de vstest no logra conectar en el
  sandbox de Linux donde se desarrolló; `dotnet test` quedó sin verificar
  en este entorno, no porque las pruebas fallen. En una máquina normal
  (Windows o Linux de escritorio) `dotnet test` debería funcionar igual.
- ✅ El RAG funciona offline tras la primera descarga del modelo
  (all-MiniLM-L6-v2, ~90 MB, cacheado en `~/.cache/huggingface`).
- ⚠️ **No verificado en Windows**: la detección de `python312.dll` y
  los pasos de PowerShell siguen la documentación de Python.NET, pero
  no se ejecutaron en una máquina Windows.
- ⚠️ **No verificado con un cliente MCP real** (Claude Desktop o el
  inspector): el servidor implementa el protocolo con el SDK oficial,
  pero la conversación de extremo a extremo no se probó.
