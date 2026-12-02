# RAG: Retrieval-Augmented Generation

RAG (Retrieval-Augmented Generation) es una técnica que combina recuperación
de información con generación de texto. En lugar de pedirle al modelo de
lenguaje que responda solo con lo que "recuerda" de su entrenamiento, primero
se buscan pasajes relevantes en una base de documentos propios y esos pasajes
se le entregan al modelo como contexto. El resultado es una respuesta
fundamentada en documentos reales, con menos alucinaciones.

## El pipeline en tres pasos

1. **Indexación.** Los documentos se dividen en fragmentos (chunks) de
   tamaño manejable, por ejemplo de 500 a 1000 caracteres, con un pequeño
   solapamiento entre fragmentos consecutivos para no perder contexto en los
   cortes.
2. **Embeddings.** Cada fragmento se convierte en un vector numérico con un
   modelo de embeddings. Fragmentos con significado parecido quedan cerca en
   el espacio vectorial. Para un demo local, un modelo pequeño como
   `all-MiniLM-L6-v2` es suficiente: corre en CPU y no necesita ninguna API.
3. **Búsqueda.** La pregunta del usuario se convierte al mismo espacio
   vectorial y se buscan los fragmentos más cercanos por similitud coseno.
   Esos fragmentos son el contexto que se entrega al modelo.

## Por qué importa el chunking

Si los fragmentos son demasiado grandes, el contexto se llena de texto
irrelevante y el modelo se distrae. Si son demasiado pequeños, se pierde el
contexto necesario para entender el pasaje. Un buen punto de partida es
cortar por párrafos o secciones, con solapamiento, y medir con preguntas
reales si los pasajes recuperados responden a la pregunta.

## Búsqueda vectorial vs. palabras clave

La búsqueda por palabras clave (como BM25) encuentra documentos que
contienen las mismas palabras de la pregunta. La búsqueda vectorial
encuentra documentos con el mismo significado, aunque usen palabras
distintas. En la práctica, muchos sistemas combinan ambas: búsqueda híbrida.
