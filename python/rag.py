"""
rag.py — RAG mínimo y 100 % local para el demo DemoMcpRag.

Pipeline completo, sin claves de API ni costo:
  documentos .md -> chunking por secciones -> embeddings locales
  (sentence-transformers/all-MiniLM-L6-v2) -> búsqueda híbrida
  (70 % similitud coseno + 30 % coincidencia de términos).

Uso como CLI:
    python rag.py "¿qué es RAG?" [--top-k 3] [--docs ./docs]

Uso como módulo (así lo llama .NET vía Python.NET):
    from rag import buscar
    resultados = buscar("¿qué es MCP?", top_k=3)
    # -> [{"texto": ..., "fuente": ..., "puntaje": 0.71}, ...]

La primera ejecución descarga el modelo de embeddings (~90 MB) a la caché
local de Hugging Face; después funciona totalmente offline.
"""

from __future__ import annotations

import argparse
import json
import os
import re
import sys
from dataclasses import asdict, dataclass

MODELO_EMBEDDINGS = "sentence-transformers/all-MiniLM-L6-v2"

# Tamaño de cada fragmento y solapamiento entre fragmentos consecutivos.
TAMANO_CHUNK = 800
SOLAPAMIENTO = 120

# Umbral de relevancia por debajo del cual un pasaje no se considera
# relevante. Sirve para distinguir "sin resultados" (Descartar) de un
# resultado válido (Procesado).
UMBRAL_RELEVANCIA = 0.30

# Peso de la similitud coseno frente a la coincidencia de términos en el
# puntaje híbrido (ver _puntaje_hibrido). El modelo de embeddings es
# anglocéntrico y las consultas son en español, así que la coincidencia
# de términos corrige los casos en que el coseno subestima un pasaje que
# trata exactamente del tema preguntado.
PESO_COSENO = 0.7

# Palabras que no aportan tema a la consulta (se ignoran al medir la
# coincidencia de términos).
STOPWORDS_ES = {
    "que", "es", "el", "la", "los", "las", "de", "del", "en", "y", "o",
    "un", "una", "unos", "unas", "como", "cómo", "por", "para", "con",
    "se", "su", "sus", "al", "lo", "le", "les", "me", "mi", "mis",
    "este", "esta", "estos", "estas", "eso", "esa", "hay", "son",
}


def _sin_acentos(texto: str) -> str:
    """Quita acentos para comparar términos (evalúo -> evaluo)."""
    import unicodedata

    return "".join(
        c for c in unicodedata.normalize("NFD", texto)
        if unicodedata.category(c) != "Mn"
    )


def terminos_consulta(pregunta: str) -> list[str]:
    """Términos con contenido de la pregunta, normalizados y sin stopwords."""
    palabras = re.findall(r"[a-záéíóúñ0-9]+", pregunta.lower())
    return [
        _sin_acentos(p) for p in palabras
        if len(p) > 2 and p not in STOPWORDS_ES
    ]


def solapamiento_terminos(terminos: list[str], texto: str) -> float:
    """Fracción de términos de la consulta presentes en el texto (0.0-1.0).

    Términos cortos (<= 4 caracteres, p. ej. "rag", "mcp") deben aparecer
    como palabra completa, para que "rag" no case con "fragmento".
    Términos largos casan por prefijo de 5 letras, para que "evalúo"
    case con "evaluación" sin necesidad de un stemmer.
    """
    if not terminos:
        return 0.0
    palabras = set(re.findall(r"[a-záéíóúñ0-9]+", _sin_acentos(texto.lower())))
    aciertos = 0
    for termino in terminos:
        if len(termino) <= 4:
            if termino in palabras:
                aciertos += 1
        elif any(palabra.startswith(termino[:5]) for palabra in palabras):
            aciertos += 1
    return aciertos / len(terminos)


@dataclass
class Pasaje:
    """Un fragmento de documento con su fuente y su puntaje de relevancia
    (0.0 a 1.0, híbrido: coseno + coincidencia de términos)."""

    texto: str
    fuente: str
    puntaje: float


# ---------------------------------------------------------------------------
# Chunking
# ---------------------------------------------------------------------------

def dividir_en_secciones(texto: str) -> list[tuple[str, str]]:
    """Divide un documento Markdown en secciones por encabezado.

    Devuelve (encabezado, cuerpo) por sección; el texto antes del primer
    encabezado queda como sección con encabezado vacío. Así cada fragmento
    conserva el tema de su sección en lugar de cortar a ciegas.
    """
    partes = re.split(r"(?m)^(#{1,3}\s+.*)$", texto)
    secciones: list[tuple[str, str]] = []
    # re.split con grupo devuelve: [pre, enc1, cuerpo1, enc2, cuerpo2, ...]
    pre = partes[0].strip()
    if pre:
        secciones.append(("", pre))
    for i in range(1, len(partes) - 1, 2):
        encabezado = partes[i].strip()
        cuerpo = partes[i + 1].strip()
        if cuerpo:
            secciones.append((encabezado, cuerpo))
    return secciones


def _ventanas(texto: str, tamano: int, solapamiento: int) -> list[str]:
    """Ventana deslizante sobre un texto, cortando en saltos de línea."""
    if len(texto) <= tamano:
        return [texto] if texto else []
    chunks: list[str] = []
    inicio = 0
    while inicio < len(texto):
        fin = inicio + tamano
        if fin < len(texto):
            # Retrocede hasta el último salto de línea dentro del fragmento.
            corte = texto.rfind("\n", inicio, fin)
            if corte > inicio + tamano // 2:
                fin = corte
        fragmento = texto[inicio:fin].strip()
        if fragmento:
            chunks.append(fragmento)
        inicio = fin - solapamiento
    return chunks


def dividir_en_chunks(texto: str, tamano: int = TAMANO_CHUNK,
                      solapamiento: int = SOLAPAMIENTO) -> list[str]:
    """Divide un texto en fragmentos de `tamano` caracteres con solapamiento.

    Primero se separa por secciones Markdown; cada sección se divide con
    ventana deslizante y cada fragmento lleva el encabezado de su sección
    como contexto, para no perder el tema al cortar. Los fragmentos vacíos
    se descartan.
    """
    texto = re.sub(r"\n{3,}", "\n\n", texto.strip())
    if not texto:
        return []
    chunks: list[str] = []
    for encabezado, cuerpo in dividir_en_secciones(texto):
        for ventana in _ventanas(cuerpo, tamano, solapamiento):
            if encabezado and not ventana.startswith(encabezado):
                chunks.append(f"{encabezado}\n{ventana}")
            else:
                chunks.append(ventana)
    return chunks


def cargar_documentos(docs_dir: str) -> list[Pasaje]:
    """Lee todos los .md de `docs_dir` y los convierte en pasajes (sin puntaje)."""
    pasajes: list[Pasaje] = []
    for nombre in sorted(os.listdir(docs_dir)):
        if not nombre.endswith(".md"):
            continue
        ruta = os.path.join(docs_dir, nombre)
        with open(ruta, encoding="utf-8") as f:
            contenido = f.read()
        for chunk in dividir_en_chunks(contenido):
            pasajes.append(Pasaje(texto=chunk, fuente=nombre, puntaje=0.0))
    if not pasajes:
        raise FileNotFoundError(f"No hay documentos .md en {docs_dir}")
    return pasajes


# ---------------------------------------------------------------------------
# Índice vectorial (embeddings locales)
# ---------------------------------------------------------------------------

class IndiceRag:
    """Índice en memoria: embeddings de los pasajes + búsqueda por similitud."""

    def __init__(self, docs_dir: str | None = None):
        from sentence_transformers import SentenceTransformer

        docs_dir = docs_dir or os.path.join(os.path.dirname(__file__), "docs")
        self.modelo = SentenceTransformer(MODELO_EMBEDDINGS)
        self.pasajes = cargar_documentos(docs_dir)
        textos = [p.texto for p in self.pasajes]
        # normalize_embeddings=True -> la similitud coseno es un producto punto.
        self.embeddings = self.modelo.encode(
            textos, normalize_embeddings=True, show_progress_bar=False
        )

    def buscar(self, pregunta: str, top_k: int = 3) -> list[Pasaje]:
        """Devuelve los `top_k` pasajes más relevantes para la pregunta.

        El puntaje es híbrido: 70 % similitud coseno de embeddings y 30 %
        coincidencia de términos de la consulta en el pasaje. La mezcla
        corrige que el modelo de embeddings (anglocéntrico) subestime
        pasajes en español que tratan exactamente del tema preguntado.
        """
        import numpy as np

        if not pregunta or not pregunta.strip():
            raise ValueError("La pregunta no puede estar vacía.")
        pregunta = pregunta.strip()
        emb_pregunta = self.modelo.encode(
            [pregunta], normalize_embeddings=True, show_progress_bar=False
        )[0]
        cosenos = np.dot(self.embeddings, emb_pregunta)
        terminos = terminos_consulta(pregunta)
        puntajes = [
            round(
                float(PESO_COSENO * cosenos[i]
                      + (1 - PESO_COSENO)
                      * solapamiento_terminos(terminos, self.pasajes[i].texto)),
                4,
            )
            for i in range(len(self.pasajes))
        ]
        mejores = sorted(range(len(self.pasajes)),
                         key=lambda i: -puntajes[i])[:top_k]
        return [
            Pasaje(
                texto=self.pasajes[i].texto,
                fuente=self.pasajes[i].fuente,
                puntaje=puntajes[i],
            )
            for i in mejores
        ]


# El índice se construye una sola vez por proceso (lazy) para no recargar
# el modelo en cada llamada desde .NET.
_indice: IndiceRag | None = None


def _get_indice() -> IndiceRag:
    global _indice
    if _indice is None:
        _indice = IndiceRag()
    return _indice


# ---------------------------------------------------------------------------
# API pública (la que invoca .NET vía Python.NET)
# ---------------------------------------------------------------------------

def buscar(pregunta: str, top_k: int = 3) -> list[dict]:
    """Busca pasajes relevantes para `pregunta`.

    Devuelve una lista de dicts con `texto`, `fuente` y `puntaje`, ordenada
    de mayor a menor similitud. Solo incluye pasajes por encima del umbral
    de relevancia; si ninguno lo supera, devuelve una lista vacía (el lado
    .NET lo traduce a Descartar, no a error).
    """
    resultados = _get_indice().buscar(pregunta, top_k=top_k)
    relevantes = [r for r in resultados if r.puntaje >= UMBRAL_RELEVANCIA]
    return [asdict(r) for r in relevantes]


def buscar_json(pregunta: str, top_k: int = 3) -> str:
    """Igual que `buscar`, pero serializado a JSON (intercambio con .NET)."""
    return json.dumps(buscar(pregunta, top_k=top_k), ensure_ascii=False)


# ---------------------------------------------------------------------------
# CLI
# ---------------------------------------------------------------------------

def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(
        description="RAG local: busca pasajes relevantes en python/docs."
    )
    parser.add_argument("pregunta", help="Pregunta en lenguaje natural.")
    parser.add_argument("--top-k", type=int, default=3,
                        help="Número de pasajes a devolver (default: 3).")
    parser.add_argument("--docs", default=None,
                        help="Carpeta con los .md (default: ./docs).")
    args = parser.parse_args(argv)

    if args.docs:
        global _indice
        _indice = IndiceRag(args.docs)
    resultados = buscar(args.pregunta, top_k=args.top_k)
    print(json.dumps(resultados, ensure_ascii=False, indent=2))
    return 0 if resultados else 1


if __name__ == "__main__":
    sys.exit(main())
