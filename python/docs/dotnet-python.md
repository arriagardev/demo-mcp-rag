# Python.NET: embeber Python dentro de .NET

Python.NET (paquete NuGet `pythonnet`) permite embeber el intérprete
CPython dentro de una aplicación .NET. El código C# puede importar módulos
de Python, llamar funciones y convertir valores entre ambos mundos sin
lanzar un proceso aparte y sin comunicación por red.

## Cómo funciona

1. La aplicación .NET localiza la DLL de CPython (`python312.dll` en
   Windows, `libpython3.12.so` en Linux) y la carga con
   `PythonEngine.Initialize()`.
2. Dentro de un bloque `using (Py.GIL())`, el código C# adquiere el GIL
   (Global Interpreter Lock) y puede importar módulos con `Py.Import()`.
3. Los objetos de Python se manipulan como `PyObject` y los valores simples
   (strings, números, listas) se convierten automáticamente en ambos
   sentidos. Para estructuras complejas, lo más práctico es intercambiar
   JSON: Python devuelve un string JSON y .NET lo deserializa.

## Cuándo conviene

Python.NET brilla cuando el ecosistema de Python tiene algo que .NET no
tiene (o no tiene tan maduro): el ejemplo clásico es el machine learning
con bibliotecas como sentence-transformers, scikit-learn o PyTorch. En vez
de reescribir un pipeline de RAG en C#, se escribe en Python y se invoca
desde .NET, donde vive el resto del sistema.

## Costos a tener en cuenta

- **El GIL.** El intérprete de Python ejecuta un solo hilo a la vez; las
  llamadas a Python desde .NET se serializan. Para un servidor de bajo
  volumen es irrelevante; para alto volumen conviene un proceso Python
  aparte o un pool.
- **Despliegue.** La máquina que ejecuta la app necesita el mismo Python
  (misma versión mayor/menor) y las bibliotecas instaladas. La ruta de la
  DLL de Python se configura con la variable de entorno `PYTHONNET_PYDLL`.
- **Errores.** Las excepciones de Python llegan a .NET como
  `PythonException`; conviene capturarlas y convertirlas en un resultado
  tipado del lado .NET en lugar de dejar que tumben el servidor.
