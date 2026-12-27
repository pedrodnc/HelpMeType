# Evaluación

Medido el 27-12-2026 en Windows 11 con un Ryzen 7 5800X.

## Método

- **Motor:** `evaluacion/test.jsonl`, 3.787 frases que no se usaron para ajustar. Las erratas se generan con `evaluacion/generar.py`: tecla vecina sobrante, duplicada, cambiada, permutada u omitida. Son sintéticas; la tasa real de cada persona varía.
- **Captura:** `tools/Integracion` inyecta pulsaciones con `SendInput` en ventanas reales y compara el texto final, carácter a carácter, con la simulación.

## Comparativa

Mismo conjunto para todos:

| Motor | Erratas es corregidas | Mal corregidas | Español correcto dañado | Erratas en | Inglés correcto dañado | Tildes puestas |
|---|---|---|---|---|---|---|
| Prototipo anterior (AutoHotkey + Python) | 54,8 % | 2,7 % | 0,11 % | 62,1 % | 0,05 % | 4,2 % |
| SymSpell (mismo léxico que este motor) | 80,3 % | 12,9 % | 0,67 % | 76,5 % | 1,77 % | 29,0 % |
| Corrector de Windows (es-ES) | 72,7 % | 24,3 % | 0,04 % | 5,6 % | 70,79 % | 45,3 % |
| **Este motor** | **88,8 %** | **2,7 %** | **0,13 %** | **86,2 %** | **0,00 %** | **83,6 %** |

El de Windows solo tiene español instalado en el equipo de prueba, así que su columna inglesa no mide su calidad en inglés.

Un DistilBERT español en ONNX, probado como sustituto del contexto, acertó menos que los n-gramas (71,7 % frente a 90,8 % eligiendo entre los mismos candidatos), con 8 ms por palabra y 373 MB. Es una sola prueba con un modelo sin ajustar. Descartado.


## Niveles

| Conjunto | Prudente | Normal | Agresivo |
|---|---|---|---|
| Erratas es corregidas / mal corregidas | 84,3 / 1,6 % | 88,8 / 2,7 % | 89,6 / 2,7 % |
| Erratas en frases técnicas | 81,5 / 1,9 % | 85,3 / 2,3 % | 86,5 / 2,3 % |
| Tildes omitidas que repone | 56,4 % | 83,6 % | 88,3 % |
| Español correcto dañado | 0,01 % | 0,13 % | 0,45 % |


El resto hasta 100 % son erratas sin tocar. Latencia del motor: p50 0,12 ms, p95 1,0 ms, p99 6,6 ms.

## Captura real

| Destino | Pulsaciones | Diferencias con lo esperado |
|---|---|---|
| Cuadro de texto Win32, hasta 133/s | 1.677 | 0 |
| Chrome, editor ProseMirror | 1.281 | 0 |
| Brave, editor ProseMirror | 710 | 0 |
| Firefox, editor ProseMirror | 710 | 1 palabra sin corregir, justo tras recibir el foco |

En Brave y Firefox también pasa la prueba de formulario: usuario y contraseña quedan intactos aunque la página cambie el foco sola, y en la barra de direcciones no se analiza nada.

Consumo: unos 50 MB de RAM privada. Latencia real por palabra: p50 0,2 ms, p99 en torno a 20 ms.

**Sin probar:** el interior de ChatGPT, Claude, WhatsApp, Discord y Obsidian, ni Edge, Opera y Vivaldi.

## Alternativas valoradas sin probar

| Opción | Motivo |
|---|---|
| Hunspell | Se usa como filtro de palabras válidas; por sí solo no tiene contexto ni teclado |
| LanguageTool | Necesita Java y un servidor; pensado para revisar texto, no para corregir al teclear |
| JamSpell, KenLM | Requieren compilar C++ (no disponible en el equipo de prueba). Este motor aplica la misma idea que KenLM, con tablas de n-gramas |
| TSF (servicio de texto de Windows) | Es la vía oficial, pero exige una DLL C++ cargada dentro de cada aplicación: un fallo cierra la app |
| Autocorrección de Windows 11 | Según las guías consultadas solo actúa en apps compatibles; no lo he comprobado en Electron |
| Espanso y derivados | Sustituyen disparadores fijos; no infieren palabras |

