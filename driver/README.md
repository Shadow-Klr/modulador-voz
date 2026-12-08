# Driver de micrófono virtual «ModuladorVoz»

Este documento describe el driver de audio propio que hará aparecer
**«Micrófono ModuladorVoz»** en Windows. Se entrega por fases para que la
aplicación se pueda usar y probar desde el principio.

## Qué hace

Un driver de audio en modo kernel (PortCls / WaveRT) que crea **dos
dispositivos unidos por dentro**:

| Dispositivo | Tipo | Quién lo usa |
|---|---|---|
| Altavoz ModuladorVoz | Salida (render) | La app escribe aquí la voz con efectos + sonidos |
| Micrófono ModuladorVoz | Entrada (capture) | Discord, juegos, OBS… lo eligen como micrófono |

Por dentro, el flujo de salida copia el audio a un **búfer circular** en
memoria del kernel y el flujo de entrada lo lee de ese mismo búfer (si está
vacío, entrega silencio). La app detecta automáticamente el dispositivo porque
su nombre contiene «ModuladorVoz».

## Base: SysVAD de Microsoft

Partimos de [SysVAD](https://github.com/microsoft/Windows-driver-samples/tree/main/audio/sysvad)
(ejemplo oficial de Microsoft, licencia MS-PL, que permite modificarlo y
redistribuirlo). Cambios previstos:

1. Quitar todo lo que no necesitamos (Bluetooth, USB, altavoces múltiples,
   APO de ejemplo, offload…) y dejar **un endpoint de salida y uno de entrada**
   (`TabletAudioSample` es el punto de partida más sencillo).
2. Renombrar dispositivo, GUIDs, nombres de endpoint e INF a «ModuladorVoz».
3. En `CMiniportWaveRTStream`: en el render, `WriteBytes` copia al búfer
   circular compartido en lugar de descartar el audio; en la captura,
   `ReadBytes` lee de ese búfer en lugar de generar un tono sinusoidal.
4. Formatos: 48 kHz, estéreo, 16 y 24 bits (los dos lados con el mismo
   formato por defecto, para no tener que convertir dentro del kernel).
5. Control de deriva: si el búfer se llena (nadie está leyendo el micrófono)
   se descarta lo más antiguo; si se vacía, se rellena con silencio.

## Fases

| Fase | Contenido | Estado |
|---|---|---|
| 1 | Aplicación completa. Puede enviar el audio a cualquier salida. Este documento y scripts de modo prueba. | ✅ Hecho |
| 2 | Fork reducido de SysVAD con nombres propios en `driver/src`, compilado en GitHub Actions con el WDK. | Pendiente |
| 3 | Búfer circular render → captura. Pruebas en una máquina virtual en modo prueba (test signing). | Pendiente |
| 4 | Firma para publicar e instalador único (app + driver). | Pendiente (requiere certificado EV) |

## Firma: lo que hay que saber

Windows 10/11 de 64 bits **solo carga drivers de kernel firmados por
Microsoft**. Hay dos caminos:

- **Desarrollo (gratis)**: activar el *modo prueba* de Windows y firmar con un
  certificado de prueba propio. Aparece una marca de agua «Modo de prueba» en
  el escritorio. Ideal en una máquina virtual. Algunos juegos con antitrampas
  (Vanguard, FACEIT, etc.) **no arrancan en modo prueba**.
- **Publicación**: certificado de firma de código **EV** (≈300 €/año), cuenta
  en el *Partner Center* de Microsoft (Hardware Dev Center) y firma por
  *attestation*: se sube el paquete del driver y Microsoft lo devuelve firmado.

## Requisitos para compilar el driver (fase 2 en adelante)

- Visual Studio 2022 con «Desarrollo para el escritorio con C++».
- Windows SDK y **WDK** de la misma versión (por ejemplo 10.0.26100).
- Recomendado: una máquina virtual (Hyper-V o VirtualBox) con Windows 11 para
  instalar el driver en modo prueba sin arriesgar tu PC principal.

## Scripts

Ejecutar en PowerShell **como administrador**:

| Script | Para qué |
|---|---|
| `scripts\obtener-sysvad.ps1` | Descarga solo la carpeta `audio/sysvad` del repositorio de ejemplos de Microsoft a `driver\sysvad-upstream` (ignorada por git) para estudiarla o empezar la fase 2. |
| `scripts\modo-prueba.ps1 -Activar` / `-Desactivar` | Activa o desactiva el modo prueba de Windows (pide reiniciar). Desactiva Secure Boot antes si tu PC lo exige. |

Los scripts de instalación del driver (`pnputil` / `devcon`) se añadirán en la
fase 3, junto con el propio driver.
