using DemoMcpRag;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ModelContextProtocol.Server;
using Python.Runtime;

// Servidor MCP por stdio: el cliente (un asistente de IA, Claude Desktop,
// un IDE, etc.) lanza este proceso y habla con él por entrada/salida
// estándar usando JSON-RPC. No hay puertos ni autenticación: es un demo local.
var builder = Host.CreateApplicationBuilder(args);

// El puente a Python se crea una sola vez; el intérprete se inicializa
// de forma perezosa en la primera llamada a la herramienta.
builder.Services.AddSingleton<PythonRagBridge>();
builder.Services.AddSingleton<BuscarEnDocsTool>();

builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

var host = builder.Build();

// Al parar el servidor (el cliente cierra stdin), apagar el intérprete
// de Python explícitamente: sin Shutdown(), el proceso puede quedarse
// colgado por los hilos que deja torch/sentence-transformers.
// Solo se apaga si se llegó a inicializar (IsInitialized).
host.Services.GetRequiredService<IHostApplicationLifetime>()
    .ApplicationStopping.Register(() =>
    {
        try
        {
            if (PythonEngine.IsInitialized)
            {
                PythonEngine.Shutdown();
            }
        }
        catch
        {
            // Apagar es best-effort; el proceso termina de todos modos.
        }
    });

await host.RunAsync();
