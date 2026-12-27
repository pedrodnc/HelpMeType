# Corrector de teclado

Autocorrector para Windows que arregla las erratas mientras escribes, como el del móvil pero pensado para un teclado físico. Español e inglés. Funciona sin conexión y no usa IA.

> **English:** real-time, system-wide autocorrect for physical keyboards on Windows (Spanish and English). Offline, no AI, ~50 MB of RAM. Corrections run inside the low-level keyboard hook, so fast typing never races with them.

| Escribes | Sale |
|---|---|
| `hols amifo eestamos lkistos para hganar` | hola amigo estamos listos para ganar |
| `ejecxutado`, `trodsoas`, `ghithub` | ejecutado, todos, GitHub |
| `programacion`, `no se si esta aqui` | programación, no sé si está aquí |
| `getUserById`, `package.json`, `@amifo` | *(sin cambios)* |

## Instalar

1. Descarga `Corrector.exe` de [Releases](../../releases).
2. Haz doble clic y pulsa **Instalar** (o **Probar sin instalar**).

No necesita administrador. Si falta [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0), Windows te ofrece descargarlo. Para quitarlo: *Configuración > Aplicaciones instaladas*.

**El ejecutable no está firmado.** SmartScreen puede avisar: *Más información > Ejecutar de todas formas*. Si tienes activado el Control inteligente de aplicaciones, Windows lo bloqueará. También puedes [compilarlo](#compilar) tú.

## Usar

- Corrige al pulsar espacio o Intro, también con puntuación pegada.
- **Ctrl+Retroceso** justo después deshace la corrección y la recuerda.
- Si borras una palabra y la reescribes igual dos veces, la aprende.
- Doble clic en el icono verde «ñ» de la bandeja para pausar. Clic derecho: agresividad, idioma, diagnóstico.

Viene activado para ChatGPT, Claude, WhatsApp, Discord, Obsidian, Brave, Chrome, Edge, Firefox, Opera y Vivaldi. Puedes añadir otras en *Editar configuración*. En cualquier otra aplicación (IDE, terminales, juegos) ni siquiera escucha el teclado.

## Privacidad

Un corrector ve lo que escribes, así que conviene saber qué hace:

- No abre ninguna conexión de red.
- Mantiene en memoria solo lo tecleado desde el último clic; no lo guarda en disco.
- En contraseñas no lee nada. En navegadores solo corrige si Windows confirma que el campo no es de contraseña, y nunca en la barra de direcciones.
- `personal.json` guarda las palabras sueltas que rechazas o que aprende.
- El registro de palabras para diagnóstico está apagado y pide confirmación.

## Cómo funciona

1. **Captura sin carreras.** Windows no entrega la siguiente tecla hasta que termina el gancho de teclado. Al llegar el espacio se calcula la corrección, se inyecta y después se deja pasar el espacio.
2. **Candidatos por coste físico.** Una tecla vecina, repetida, sobrante, omitida o permutada tiene su propio coste. Se buscan en un árbol de 230.000 palabras.
3. **Contexto.** Una tabla de frecuencias de grupos de dos y tres palabras decide entre candidatos y tildes. La palabra siguiente puede cambiar la tilde de la anterior.

El detalle, la comparativa con SymSpell y el corrector de Windows, y las pruebas están en [docs/evaluacion.md](docs/evaluacion.md).

| Conjunto reservado, nivel Normal | |
|---|---|
| Erratas en español corregidas | 88,8 % |
| Erratas en inglés corregidas | 86,2 % |
| Tildes repuestas | 83,6 % |
| Palabras correctas dañadas (es / en) | 0,13 % / 0,00 % |

Las erratas de evaluación son sintéticas.

## Limitaciones

- Una errata que forma otra palabra válida (`uy` por `y`) casi nunca se detecta.
- Las tildes que dependen del sentido (`él`/`el`) fallan a veces.
- Justo después de un clic, si la aplicación no informa de la posición del cursor, la primera palabra no se corrige.
- Los editores de código web no se distinguen de un campo normal: pausa el corrector al usarlos.
- Solo teclados QWERTY; las teclas vecinas siguen la distribución española.

## Compilar

Con el SDK de .NET 10:

```
dotnet publish src/Corrector -c Release --self-contained false -o publicado
set CORRECTOR_MODELO=%CD%\modelo\modelo.bin
dotnet test tests -c Release
```

| Carpeta | Contenido |
|---|---|
| `src/Motor` | Corrección y espejo de texto, sin dependencias de Windows |
| `src/Corrector` | Ganchos, bandeja, accesibilidad e instalador |
| `tools/Evaluar` | Mide el motor con `evaluacion/*.jsonl` |
| `tools/Integracion` | Teclea de verdad en ventanas y navegadores y compara el resultado |
| `tools/Construir` | Regenera el modelo a partir de los corpus |

## Licencia

Código: [MIT](LICENSE). `modelo/modelo.bin` y los datos de `evaluacion/` derivan de terceros y tienen [sus propias condiciones](licencias/TERCEROS.md).
