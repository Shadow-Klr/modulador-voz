# Driver de micrófono virtual «ModuladorVoz»

Driver de audio en modo kernel (PortCls / WaveRT) que crea **dos dispositivos
unidos por dentro**:

| Dispositivo en Windows | Tipo | Quién lo usa |
|---|---|---|
| Altavoces (ModuladorVoz) | Salida | La app escribe aquí la voz con efectos y los sonidos |
| Micrófono (ModuladorVoz) | Entrada | Discord, juegos, OBS… lo eligen como micrófono |

La app detecta el dispositivo porque su nombre contiene «ModuladorVoz».

> **Estado: probado solo en máquinas virtuales de GitHub** (Windows Server 2025).
> Allí se instala, y un tono reproducido en el altavoz llega sin cortes al
> micrófono. Falta probarlo en un PC real con Windows 11 y con juegos.

## Cómo está hecho

Es una adaptación de
[simpleaudiosample](https://github.com/microsoft/Windows-driver-samples/tree/main/audio/simpleaudiosample),
la versión reducida de SysVAD de Microsoft (licencia MS-PL, ver
[`LICENSE-MS-PL.txt`](LICENSE-MS-PL.txt)). Cambios principales:

- `src/Main/AudioRing.h`: búfer circular entre salida y entrada. Acumula un
  pequeño colchón antes de entregar audio, descarta lo más antiguo si nadie lee
  el micrófono y rellena con silencio si falta audio.
- `src/Main/Loopback.cpp`: instancia única del búfer, protegida con un spin lock.
- `src/Main/minwavertstream.cpp`: la salida escribe en el búfer y la entrada lee
  de él, en lugar de guardar en un archivo y generar un tono.
- Formato único en los dos lados: 48 kHz, 16 bits, estéreo.
- Sin controles de volumen por hardware: Windows aplica volumen y silencio.
- El contenido protegido (DRM) llega al micrófono como silencio.

Requiere Windows 11 (21H2 o posterior), x64.

## Fases

| Fase | Contenido | Estado |
|---|---|---|
| 1 | Aplicación completa y scripts de modo prueba | Hecho |
| 2 | Driver con nombres propios, compilado en GitHub Actions | Hecho |
| 3 | Pruebas automáticas en una máquina virtual en modo prueba | Hecho |
| 4 | Prueba en un PC real e instalación con script | Pendiente |
| 5 | Firma para publicar e instalador único (app y driver) | Pendiente (requiere certificado EV) |

## Compilar

GitHub Actions lo compila en cada cambio (**Actions → Compilar driver**) y
publica el artefacto `ModuladorVoz-driver-PRUEBA-x64`.

Para compilarlo en un PC hacen falta Visual Studio con «Desarrollo para el
escritorio con C++» y los paquetes del WDK. Desde la carpeta `driver`:

```powershell
nuget restore packages.config -PackagesDirectory packages
msbuild ModuladorVozDriver.sln -p:Configuration=Release -p:Platform=x64 -p:_NT_TARGET_VERSION=0xA00000B
```

Pruebas:

- `tests/AudioRingTests.cpp`: el búfer circular, sin driver ni WDK.
- `tests/LoopbackTest`: con el driver instalado, reproduce un tono en el altavoz
  y lo analiza en el micrófono. GitHub Actions la ejecuta en cada cambio.

## Firma: lo que hay que saber

Windows 10/11 de 64 bits **solo carga drivers de kernel firmados por
Microsoft**. Hay dos caminos:

- **Desarrollo (gratis)**: activar el *modo prueba* de Windows y firmar con un
  certificado de prueba. Exige desactivar Secure Boot, muestra la marca de agua
  «Modo de prueba» y reduce la protección del equipo. Algunos juegos con
  antitrampas (Vanguard, FACEIT, etc.) **no arrancan en modo prueba**.
- **Publicación**: certificado de firma de código **EV** (≈300 €/año), cuenta
  en el *Partner Center* de Microsoft (Hardware Dev Center) y firma por
  *attestation*: se sube el paquete del driver y Microsoft lo devuelve firmado.

Con BitLocker activado, guarda la clave de recuperación y suspende BitLocker
antes de cambiar Secure Boot.

## Scripts

| Script | Para qué |
|---|---|
| `scripts\obtener-sysvad.ps1` | Descarga SysVAD a `driver\sysvad-upstream` (ignorada por git) como referencia. |
| `scripts\modo-prueba.ps1 -Activar` / `-Desactivar` | Activa o desactiva el modo prueba de Windows (como administrador; pide reiniciar). |
