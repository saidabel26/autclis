# autclis

[English](README.md) | **Español**

[![Última versión](https://img.shields.io/github/v/release/saidabel26/autclis?label=versi%C3%B3n)](https://github.com/saidabel26/autclis/releases/latest)
[![Licencia: MIT](https://img.shields.io/badge/licencia-MIT-blue.svg)](LICENSE)
![Windows 10/11](https://img.shields.io/badge/plataforma-Windows%2010%20%7C%2011-0078D6)

Una pequeña app para Windows que hace clics automáticos y graba y reproduce macros de teclado y mouse ("comportamientos"), con detección en pantalla opcional para que una macro espere a que aparezca algo en lugar de depender de tiempos fijos.

> Transparencia: este proyecto se creó completamente con IA a partir de los requisitos y decisiones de su autor.

<p align="center">
  <img src="docs/images/auto-click.png" alt="Pestaña Auto clic" width="380">
  <img src="docs/images/behaviors.png" alt="Pestaña Comportamientos" width="380">
</p>

## Descarga

Descarga la última versión desde la [**página de Releases**](https://github.com/saidabel26/autclis/releases/latest):

| Archivo | Qué es |
| --- | --- |
| [**autclis-setup.exe**](https://github.com/saidabel26/autclis/releases/latest/download/autclis-setup.exe) (recomendado) | Instalador. Se instala solo para tu usuario (sin permisos de administrador), agrega autclis al menú Inicio y, si quieres, al escritorio, y se desinstala desde **Configuración → Aplicaciones**. |
| [**autclis.exe**](https://github.com/saidabel26/autclis/releases/latest/download/autclis.exe) | Versión portable. Sin instalar: ponla donde quieras y ábrela con doble clic. |

Requisitos: Windows 10 u 11 (64 bits). No necesitas nada más; el entorno de .NET viene incluido.

**Windows SmartScreen:** las versiones todavía no están firmadas digitalmente, así que Windows puede mostrar *"Windows protegió su PC"* la primera vez. Haz clic en **Más información → Ejecutar de todos modos**. Puedes confirmar que el archivo es el oficial revisando su hash, como se explica en [SECURITY.md](SECURITY.md).

## Funciones

**Auto clic**
- Clic izquierdo o derecho cada N milisegundos, segundos, minutos u horas.
- Un número fijo de repeticiones (1–100) o infinitas, con cuenta regresiva configurable antes de empezar.

**Comportamientos (macros)**
- Graba teclas, botones del mouse, rueda y movimiento del cursor, y reprodúcelos una vez, varias veces o en bucle.
- Los tiempos se reproducen con una precisión de alrededor de 1 ms, incluida la pausa entre tu última acción y el momento en que detuviste la grabación (útil para esperar animaciones antes de la siguiente vuelta).
- Cada grabación se guarda como un archivo local `.autclis` (JSON) en la carpeta que elijas.

**Detección (opcional)**
- Activa el interruptor **Detección** en la pestaña Comportamientos para que un comportamiento espere a que aparezca algo en pantalla (un aviso, un botón, una barra) en lugar de una espera fija. Mira [Cómo usar la detección](#cómo-usar-la-detección).

**General**
- Cinco atajos globales, todos configurables en **Ajustes** haciendo clic en un campo y pulsando la combinación.
- Interfaz en inglés y español, 10 paletas de color, modo compacto y ventana siempre visible encima de las demás.

| Acción | Atajo por defecto |
| --- | --- |
| Iniciar / detener auto clic | Ctrl+F6 |
| Iniciar grabación | Ctrl+F7 |
| Detener grabación | Ctrl+F8 |
| Reproducir / detener comportamiento | Ctrl+F9 |
| Capturar señal | Ctrl+F10 |

## Cómo usar la detección

1. Elige una carpeta para las grabaciones en **Ajustes** y empieza a grabar en **Comportamientos**.
2. Cuando aparezca en pantalla algo que quieras esperar, pulsa **Capturar señal** (Ctrl+F10). autclis toma una captura y marca ese momento; la grabación sigue. Puedes hacerlo varias veces.
3. Detén la grabación. Por cada marca, autclis muestra la captura dentro de su ventana: arrastra un rectángulo sobre la parte que quieres esperar (elige algo que no cambie, como un texto) y elige qué pasa cuando aparezca:
   - **Esperar y seguir como se grabó**: reproduce el resto de la grabación tal como se grabó, desde que aparece la señal. Sirve para cualquier macro.
   - **Clics mientras se vea**: reemplaza tu ráfaga de clics por clics al mismo ritmo mientras la señal siga visible. Pensado para minijuegos de clics rápidos.
4. Activa **Detección** y reproduce el comportamiento.

Para una grabación hecha sin marcas, pulsa Capturar señal fuera de una grabación mientras se vea la señal: se colocará en la pausa más larga de la grabación.

Si una señal no aparece dentro del **Límite de espera de señal** configurado en Ajustes (30 segundos por defecto, hasta 999 horas), esa vuelta se corta y empieza la siguiente. Procura que la ventana de autclis no tape la zona de la señal.

## Dónde se guardan tus datos

- Ajustes: `%APPDATA%\autclis\settings.json`
- Grabaciones: la carpeta elegida en Ajustes (archivos `.autclis`)
- Errores, si los hay: `%APPDATA%\autclis\error.log`

No se envía nada por internet.

## Licencia

[MIT](LICENSE). Usa la automatización solo donde esté permitido, incluidas las reglas de cualquier juego o servicio con el que la uses.
