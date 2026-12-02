using System.Text.Json;
using Python.Runtime;

namespace DemoMcpRag;

/// <summary>
/// Puente entre .NET y el RAG de Python (<c>python/rag.py</c>) usando
/// Python.NET: el intérprete CPython se embebe en el proceso .NET, sin
/// lanzar otro proceso ni usar red.
///
/// Resolución de rutas (en este orden):
///   - Carpeta de Python: variable <c>DEMO_RAG_PYTHON_DIR</c>, o se busca
///     <c>python/rag.py</c> subiendo desde el ejecutable.
///   - Entorno virtual: variable <c>DEMO_PYTHON_VENV</c> (o
///     <c>VIRTUAL_ENV</c>), o un <c>.venv</c> junto a la carpeta python.
///     Sus site-packages se añaden al <c>sys.path</c> del intérprete.
///   - DLL de Python: variable <c>PYTHONNET_PYDLL</c>, o ubicaciones
///     habituales de Linux; en Windows se delega en la detección de
///     pythonnet (<c>python312.dll</c>).
/// </summary>
public sealed class PythonRagBridge
{
    // Rutas explícitas (opcionales); si son null se resuelven de forma
    // perezosa en EnsureInitialized, para que construir el puente nunca
    // lance excepciones: los fallos de resolución se traducen en
    // Reintentar cuando el RAG se usa de verdad.
    private readonly string? _pythonDirOverride;
    private readonly string? _venvDirOverride;
    private string? _pythonDir;
    private string? _venvDir;

    // El intérprete es único por proceso: la inicialización es estática para
    // que varias instancias del puente (p. ej. en las pruebas) no intenten
    // inicializar Python dos veces.
    private static readonly object s_initLock = new();
    private static bool s_initialized;
    private static bool s_sysPathConfigurado;

    public PythonRagBridge(string? pythonDir = null, string? venvDir = null)
    {
        _pythonDirOverride = pythonDir;
        _venvDirOverride = venvDir;
    }

    /// <summary>
    /// Ejecuta la búsqueda RAG y devuelve el resultado como unión
    /// <see cref="HandleResult"/>: Procesado, Reintentar o Descartar.
    /// Nunca lanza excepciones por fallos del RAG: los traduce al caso
    /// correspondiente de la unión.
    /// </summary>
    public HandleResult Buscar(string pregunta, int topK = 3)
    {
        if (string.IsNullOrWhiteSpace(pregunta))
        {
            return new Descartar("La pregunta está vacía.");
        }

        if (topK < 1)
        {
            topK = 1;
        }

        try
        {
            EnsureInitialized();
            string json = LlamarRag(pregunta.Trim(), topK);
            var pasajes = JsonSerializer.Deserialize<List<Pasaje>>(
                json,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? [];
            return pasajes.Count == 0
                ? new Descartar(
                    "Ningún pasaje superó el umbral de relevancia para esta pregunta.")
                : new Procesado(pasajes);
        }
        catch (PythonException ex)
        {
            // Fallo transitorio del lado Python (modelo, imports, etc.).
            return new Reintentar($"El motor de Python falló: {ex.Message}");
        }
        catch (Exception ex)
        {
            // Cualquier otro fallo del puente (DLL no encontrada, rutas no
            // resueltas, conversiones de tipos, etc.): también es
            // reintentable. La unión es el contrato: Buscar nunca lanza
            // una excepción sin manejar que tumbe el servidor MCP. El tipo
            // de la excepción va en el mensaje para poder diagnosticarlo.
            return new Reintentar(
                $"No se pudo iniciar el intérprete de Python: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private string LlamarRag(string pregunta, int topK)
    {
        using (Py.GIL())
        {
            using PyObject rag = Py.Import("rag");
            using PyObject resultado = rag.InvokeMethod(
                "buscar_json",
                [pregunta.ToPython(), topK.ToPython()]);
            return resultado.As<string>();
        }
    }

    private void EnsureInitialized()
    {
        if (s_initialized)
        {
            return;
        }

        lock (s_initLock)
        {
            if (s_initialized)
            {
                return;
            }

            // Runtime.PythonDLL solo se puede fijar ANTES de inicializar:
            // si un intento anterior dejó el runtime ya inicializado (p. ej.
            // falló ConfigurarSysPath a mitad), volver a fijarlo lanza
            // InvalidOperationException. Por eso se pregunta primero.
            if (!PythonEngine.IsInitialized)
            {
                Runtime.PythonDLL = ResolverPythonDll();
                PythonEngine.Initialize();
            }

            _pythonDir = _pythonDirOverride ?? ResolverPythonDir();
            _venvDir = _venvDirOverride ?? ResolverVenvDir();
            // ConfigurarSysPath es reejecutable (los insert duplican entradas
            // sin daño y el filtro es idempotente), así que si un intento
            // anterior falló a mitad, el siguiente lo completa.
            if (!s_sysPathConfigurado)
            {
                ConfigurarSysPath();
                s_sysPathConfigurado = true;
            }
            s_initialized = true;
        }
    }

    private void ConfigurarSysPath()
    {
        using (Py.GIL())
        {
            using PyObject sys = Py.Import("sys");
            using PyObject path = sys.GetAttr("path");
            // insert(0, ...) y no append: el intérprete embebido ya trae
            // los site-packages del sistema en sys.path (p. ej. un
            // typing_extensions viejo de Ubuntu en /usr/lib/python3/
            // dist-packages). El venv debe ir PRIMERO para que sus
            // paquetes (torch, transformers, sentence-transformers) ganen
            // a los del sistema; si no, la importación de torch falla con
            // "cannot import name 'Format' from 'typing_extensions'".
            if (_venvDir is not null)
            {
                string sitePackages = Path.Combine(
                    _venvDir, "lib", "python3.12", "site-packages");
                if (!Directory.Exists(sitePackages))
                {
                    // Layout de Windows.
                    sitePackages = Path.Combine(_venvDir, "Lib", "site-packages");
                }
                if (Directory.Exists(sitePackages))
                {
                    path.InvokeMethod("insert", [0.ToPython(), sitePackages.ToPython()]);
                }
            }
            // _pythonDir ya quedó resuelto en EnsureInitialized.
            path.InvokeMethod("insert", [0.ToPython(), _pythonDir!.ToPython()]);

            // Quitar los dist-packages del SISTEMA de sys.path. El intérprete
            // embebido es el Python del sistema, así que su sys.path trae
            // /usr/lib/python3/dist-packages, con paquetes viejos de Ubuntu
            // (p. ej. pandas compilado contra numpy 1.x). Si uno de esos
            // paquetes se importa (sklearn hace `import pandas`), sus
            // extensiones C fallan contra el numpy 2.x del venv con
            // "numpy.dtype size changed, may indicate binary incompatibility".
            // En el venv normal esos dist-packages no están en sys.path y
            // el import falla limpio (ModuleNotFoundError), que sklearn
            // maneja; aquí reproducimos ese comportamiento.
            //
            // El filtro se ejecuta como código Python en vez de convertir
            // sys.path a List<string> con .As<>: esa conversión no es
            // fiable en pythonnet (InvalidCastException). El literal del
            // venv se serializa como JSON, que es también un literal de
            // cadena válido en Python.
            string venvLiteral = _venvDir is null
                ? "None"
                : JsonSerializer.Serialize(_venvDir);
            PythonEngine.Exec($"""
                import sys
                _venv = {venvLiteral}
                sys.path = [p for p in sys.path
                            if "dist-packages" not in p
                            or (_venv is not None and p.startswith(_venv))]
                """);
        }
    }

    private static string ResolverPythonDll()
    {
        string? desdeEnv = Environment.GetEnvironmentVariable("PYTHONNET_PYDLL");
        if (!string.IsNullOrWhiteSpace(desdeEnv) && File.Exists(desdeEnv))
        {
            return desdeEnv;
        }

        string[] candidatosLinux =
        [
            "/usr/lib/x86_64-linux-gnu/libpython3.12.so",
            "/usr/lib/x86_64-linux-gnu/libpython3.12.so.1.0",
            "/usr/local/lib/libpython3.12.so",
            "/usr/lib/libpython3.12.so",
        ];
        foreach (string candidato in candidatosLinux)
        {
            if (File.Exists(candidato))
            {
                return candidato;
            }
        }

        if (OperatingSystem.IsWindows())
        {
            // pythonnet localiza python312.dll por registro y PATH.
            return "python312.dll";
        }

        throw new InvalidOperationException(
            "No se encontró la biblioteca compartida de Python 3.12. " +
            "Define PYTHONNET_PYDLL con la ruta completa a libpython3.12.so " +
            "(Linux) o python312.dll (Windows).");
    }

    private static string ResolverPythonDir()
    {
        string? desdeEnv = Environment.GetEnvironmentVariable("DEMO_RAG_PYTHON_DIR");
        if (!string.IsNullOrWhiteSpace(desdeEnv) && File.Exists(Path.Combine(desdeEnv, "rag.py")))
        {
            return desdeEnv;
        }

        foreach (string dir in Ancestros(AppContext.BaseDirectory))
        {
            string candidato = Path.Combine(dir, "python");
            if (File.Exists(Path.Combine(candidato, "rag.py")))
            {
                return candidato;
            }
        }

        throw new InvalidOperationException(
            "No se encontró python/rag.py. Ejecuta desde la raíz del repo o " +
            "define DEMO_RAG_PYTHON_DIR con la ruta a la carpeta python.");
    }

    private static string? ResolverVenvDir()
    {
        string? desdeEnv = Environment.GetEnvironmentVariable("DEMO_PYTHON_VENV")
            ?? Environment.GetEnvironmentVariable("VIRTUAL_ENV");
        if (!string.IsNullOrWhiteSpace(desdeEnv) && Directory.Exists(desdeEnv))
        {
            return desdeEnv;
        }

        foreach (string dir in Ancestros(AppContext.BaseDirectory))
        {
            string candidato = Path.Combine(dir, ".venv");
            if (Directory.Exists(candidato))
            {
                return candidato;
            }
        }

        return null; // Sin venv: se usan los site-packages del sistema.
    }

    private static IEnumerable<string> Ancestros(string inicio)
    {
        string? actual = Path.GetFullPath(inicio);
        for (int i = 0; i < 8 && actual is not null; i++)
        {
            yield return actual;
            actual = Path.GetDirectoryName(actual);
        }
    }
}
