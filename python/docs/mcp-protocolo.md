# MCP: Model Context Protocol

MCP (Model Context Protocol) es un protocolo abierto que estandariza cómo las
aplicaciones le dan contexto a los modelos de lenguaje. Antes de MCP, cada
integración entre un asistente de IA y una herramienta era a medida: el
asistente tenía que conocer el formato exacto de cada API. MCP define un
contrato común y convierte esa integración en algo reutilizable.

## Los tres primitivos

MCP expone tres tipos de capacidades desde un servidor hacia un cliente
(por ejemplo, un asistente o un IDE):

- **Tools (herramientas).** Funciones que el modelo puede invocar: buscar
  en documentos, consultar una base de datos, crear un ticket. Cada tool
  declara su nombre, su descripción y el esquema de sus parámetros. Esto es
  tool calling / function calling con un contrato estándar.
- **Resources (recursos).** Datos que el cliente puede leer: archivos,
  registros, el contenido de un documento. Son de solo lectura y el modelo
  los usa como contexto.
- **Prompts.** Plantillas de instrucciones reutilizables que el servidor
  ofrece al cliente.

## Transporte

Un servidor MCP puede comunicarse por stdio (el cliente lanza el servidor
como un subproceso y hablan por entrada/salida estándar) o por HTTP con
Server-Sent Events. El transporte por stdio es el más simple para un demo
local: no hay puertos, ni autenticación, ni red.

## MCP en .NET

El SDK oficial de C# (`ModelContextProtocol` en NuGet) permite construir un
servidor MCP con pocas líneas: se registra el servidor, se anotan las
herramientas con `[McpServerTool]` y el SDK se encarga del protocolo JSON-RPC
por debajo. Una tool en C# es un método normal con parámetros tipados; el
SDK genera el esquema JSON a partir de la firma del método.

## Por qué importa para un ingeniero .NET

MCP convierte cualquier capacidad de un sistema existente en algo que un
agente de IA puede usar. Para quien moderniza sistemas legacy, es el puente
natural: exponer las operaciones del sistema como tools MCP sin reescribirlo.
