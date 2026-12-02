"""Smoke test del RAG (stdlib, sin pytest).

Uso:
    python test_rag.py            # usa el venv del repo (.venv)
"""

import os
import sys
import unittest

sys.path.insert(0, os.path.dirname(__file__))

import rag


class TestChunking(unittest.TestCase):
    def test_texto_corto_no_se_divide(self):
        self.assertEqual(rag.dividir_en_chunks("hola"), ["hola"])

    def test_texto_largo_se_divide_con_solapamiento(self):
        texto = ("palabra " * 500).strip()
        chunks = rag.dividir_en_chunks(texto, tamano=100, solapamiento=20)
        self.assertGreater(len(chunks), 1)
        # El solapamiento hace que el final de un chunk aparezca al inicio del siguiente.
        self.assertIn(chunks[0][-20:], chunks[1])


class TestDocumentos(unittest.TestCase):
    def test_carga_los_cuatro_docs(self):
        docs_dir = os.path.join(os.path.dirname(__file__), "docs")
        pasajes = rag.cargar_documentos(docs_dir)
        fuentes = {p.fuente for p in pasajes}
        self.assertEqual(
            fuentes,
            {"rag-conceptos.md", "mcp-protocolo.md",
             "dotnet-python.md", "evaluacion-llm.md"},
        )
        self.assertGreater(len(pasajes), 4)


@unittest.skipUnless(
    os.environ.get("RAG_SMOKE_EMBEDDINGS", "1") == "1",
    "RAG_SMOKE_EMBEDDINGS=0 salta la prueba con el modelo real.",
)
class TestBusqueda(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.indice = rag.IndiceRag()

    def test_pregunta_sobre_rag_recupera_rag_conceptos(self):
        resultados = self.indice.buscar("¿qué es RAG?", top_k=3)
        self.assertEqual(resultados[0].fuente, "rag-conceptos.md")
        self.assertGreaterEqual(resultados[0].puntaje, 0.5)

    def test_pregunta_sobre_mcp_recupera_mcp_protocolo(self):
        resultados = self.indice.buscar("¿qué es el protocolo MCP?", top_k=3)
        self.assertEqual(resultados[0].fuente, "mcp-protocolo.md")

    def test_pregunta_sin_relacion_queda_bajo_el_umbral(self):
        resultados = self.indice.buscar(
            "¿cuántos gramos de harina lleva un pastel de chocolate?", top_k=3
        )
        self.assertTrue(
            all(r.puntaje < rag.UMBRAL_RELEVANCIA for r in resultados),
            f"Se esperaba que ningún pasaje superara el umbral: {resultados}",
        )

    def test_buscar_devuelve_lista_vacia_bajo_el_umbral(self):
        self.assertEqual(
            rag.buscar("¿cuántos gramos de harina lleva un pastel de chocolate?"),
            [],
        )

    def test_pregunta_vacia_lanza_value_error(self):
        with self.assertRaises(ValueError):
            rag.buscar("   ")


if __name__ == "__main__":
    unittest.main(verbosity=2)
