# Evaluación de LLMs en producción

Cambiar un sistema con un LLM es fácil; saber si el cambio lo mejoró o lo
empeoró es lo difícil. La evaluación es el proceso de correr el sistema
sobre un conjunto de casos de prueba y medir la calidad de las respuestas.
Sin una evaluación confiable, cada despliegue es una apuesta.

## El problema del ruido en la medición

Dos fuentes de ruido contaminan la medición cuando se usan LLMs para
evaluar:

- **El juez varía.** Un LLM que actúa como juez puede dar puntajes distintos
  a la misma respuesta en corridas repetidas. Airbnb reportó que el puntaje
  de su juez variaba alrededor de 1 % entre corridas.
- **Las referencias cambian.** Si las respuestas de referencia se generan
  con un LLM, cada regeneración produce respuestas distintas; en el caso de
  Airbnb, cerca del 75 % de las respuestas de referencia cambiaban entre
  corridas.

El problema es de escala: las mejoras que se buscan detectar son de apenas
1 a 3 %. Si el ruido de la medición es del mismo orden que la mejora, no se
puede distinguir una mejora real de un artefacto de la medición.

## Cómo estabilizar la evaluación

La receta que usó Airbnb tiene tres ingredientes:

1. **Cachear referencias y puntajes.** Guardar las respuestas de referencia
   y los puntajes del juez por muestra y configuración, para que la misma
   evaluación siempre mida lo mismo.
2. **Parches pequeños.** Corregir un problema concreto con un adaptador
   ligero (por ejemplo, LoRA), entrenado en menos de una hora en una GPU,
   validado con dos controles y desplegado en canario con rollback
   automático. Un hotfix el mismo día, sin reentrenar el modelo completo.
3. **Probar el pipeline completo.** Evaluar el sistema de punta a punta,
   no solo el modelo, porque los fallos aparecen en las uniones entre
   componentes: el chunking, la recuperación, el prompt y la generación.

## Qué mide un buen conjunto de evaluación

Un buen conjunto de evaluación cubre los casos que importan en producción:
preguntas frecuentes, casos borde y los fallos que ya ocurrieron antes
(regresiones). Cada caso tiene una respuesta esperada y un criterio claro
de qué cuenta como correcto. La evaluación no sustituye las pruebas de
software tradicionales: las complementa.
