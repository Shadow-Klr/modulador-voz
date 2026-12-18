# 🎙 Modulador de Voz

Modulador de voz **gratuito** para Windows: cambia tu voz en tiempo real y
lanza sonidos desde una carpeta, y todo sale por un **micrófono virtual** que
puedes elegir en Discord, juegos, OBS o cualquier programa.

> Estado: **primera versión (0.1)**. La aplicación está completa; el driver del
> micrófono virtual propio está en desarrollo por fases (ver
> [`driver/README.md`](driver/README.md)).

## Funciones

- **Efectos de voz en tiempo real**: Normal, Grave, Agudo, Robot, Eco, Radio,
  Antiterrorista, Cantante virtual, Demonio, Ardilla, Reverb y Distorsión.
- **Efecto personalizado** con deslizadores (tono, graves, robot, distorsión,
  filtro de radio, eco, reverb y volumen) y **presets guardables**.
- **Soundboard**: elige una carpeta con `.mp3`, `.wav` u `.ogg` y cada archivo
  aparece como un botón. Pulsar un sonido que ya suena lo detiene.
- **Atajos de teclado globales** por sonido y generales (detener todos los
  sonidos, activar/desactivar efectos, silenciar micro). Funcionan aunque estés
  jugando con la ventana en segundo plano.
- **Monitor**: escucha en tus auriculares tu voz con efectos y/o los sonidos.
- Puerta de ruido, volumen de micro, medidores de nivel y limitador para que
  nunca sature.
- Interfaz oscura, totalmente en español. Recuerda tus ajustes.

## Cómo funciona

```
Tu micrófono ─► efectos ─┬─► + sonidos ─► «Altavoz ModuladorVoz» ══► «Micrófono ModuladorVoz» ─► Discord / juego
                         └─► monitor (tus auriculares, opcional)
```

El driver propio crea un par de dispositivos unidos por dentro: lo que la app
reproduce en el *altavoz* virtual aparece en el *micrófono* virtual.

## Descargar

Cada cambio en GitHub compila automáticamente un ejecutable. Ve a la pestaña
**Actions → Compilar**, abre la última ejecución correcta y descarga el
artefacto **ModuladorVoz-win-x64** (contiene `ModuladorVoz.exe`, no necesita
instalar .NET).

Requisitos: Windows 10 (2004) o Windows 11, x64.

## Uso

1. Abre `ModuladorVoz.exe`.
2. En **Dispositivos** elige tu micrófono real y, como **Salida**, el
   dispositivo «ModuladorVoz» (si aún no tienes el driver, elige tus
   auriculares para probar los efectos).
3. Pulsa **▶ Activar**.
4. En Discord / el juego, elige **Micrófono ModuladorVoz** como dispositivo de
   entrada.
5. Elige un efecto o ajusta los deslizadores. Para el soundboard pulsa
   **📁 Carpeta…** y luego **⌨ Asignar atajo** en cada sonido.

Los ajustes se guardan en `%AppData%\ModuladorVoz\` (`ajustes.json`,
`presets.json` y `registro.txt` con los errores).

## Compilar desde el código

Necesitas el [SDK de .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0)
(o Visual Studio 2026 con la carga de trabajo «Desarrollo de escritorio de
.NET»).

```powershell
git clone https://github.com/Shadow-Klr/modulador-voz
cd modulador-voz
dotnet test tests/ModuladorVoz.Core.Tests     # pruebas del motor de audio
dotnet run --project src/ModuladorVoz.App      # abre la aplicación
```

Ejecutable autocontenido:

```powershell
dotnet publish src/ModuladorVoz.App -c Release -r win-x64 --self-contained `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -o publish
```

## Estructura

| Carpeta | Contenido |
|---|---|
| `src/ModuladorVoz.Core` | Motor de audio multiplataforma: efectos DSP, mezclador del soundboard, presets. Sin dependencias de Windows, con pruebas. |
| `src/ModuladorVoz.App` | Aplicación WPF (.NET 10): interfaz, dispositivos WASAPI, atajos globales, carga de sonidos. |
| `tests/ModuladorVoz.Core.Tests` | Pruebas unitarias (xUnit) de los efectos y la mezcla. |
| `driver/` | Diseño, plan y scripts del driver de micrófono virtual. |

### Detalles técnicos

- **Audio**: [NAudio 3](https://github.com/naudio/NAudio) con
  `WasapiRecorder` / `WasapiPlayer` (modo compartido, baja latencia vía
  IAudioClient3 cuando está disponible, prioridad MMCSS «Pro Audio»).
- **Motor interno**: mono, 48 kHz, `float`. La salida se adapta al formato
  nativo de cada dispositivo para que Windows no tenga que convertir nada.
- **Cambio de tono**: *phase vocoder* (FFT de 2048, solape ×4, ≈32 ms de
  latencia), que mantiene la voz clara incluso una octava abajo (Demonio).
- **Reverb**: estilo Freeverb. **Robot**: modulador en anillo + filtro peine.
  **Radio**: paso banda de 4.º orden + saturación.
- **Latencia total** típica: 50–70 ms (captura 20 ms + efectos + salida 30 ms).

## Licencia

Pendiente de elegir.
