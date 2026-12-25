<p align="center">
  <a href="./README.md">English</a> · Español
</p>

<p align="center">
  <a href="https://cybergems.org/es/apps/cybersnap/">
    <img src="https://cybergems.org/banners/es/cybersnap.png" alt="Captura, anota y graba tu pantalla" />
  </a>
</p>

<p align="center">
  <a href="https://github.com/CyberGems/CyberSnap/releases/latest"><img src="https://img.shields.io/badge/dynamic/xml?url=https%3A%2F%2Fraw.githubusercontent.com%2FCyberGems%2FCyberSnap%2Fmain%2Fsrc%2FCyberSnap%2FCyberSnap.csproj&query=%2FProject%2FPropertyGroup%2FVersion&prefix=%20Descargar%20v&suffix=%20&style=for-the-badge&label=&labelColor=0891B2&color=0891B2" alt="Descargar la última versión" /><img src="https://img.shields.io/badge/Windows_10%2F11_(64--bit)-2563EB?style=for-the-badge" alt="Windows 10/11 (64 bits)" /></a>
  &nbsp;<a href="https://github.com/CyberGems/CyberSnap/releases"><img src="https://img.shields.io/badge/Todas_las_versiones-30363D?style=for-the-badge&logo=github&logoColor=white" alt="Todas las versiones" /></a>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Licencia-GPL--3.0--only-1F2428.svg?style=flat-square&color=334155" alt="Licencia" />&nbsp;
  <img src="https://img.shields.io/badge/Plataforma-Windows_10%2F11-1F2428.svg?style=flat-square&color=334155" alt="Plataforma" />&nbsp;
  <img src="https://img.shields.io/badge/.NET-10-1F2428.svg?style=flat-square&logo=dotnet&logoColor=white&color=334155" alt=".NET" />&nbsp;
  <a href="https://github.com/CyberGems/CyberSnap/wiki/Home-es"><img src="https://img.shields.io/badge/Wiki-Documentaci%C3%B3n-1F2428?style=flat-square&logo=gitbook&logoColor=white&color=334155" alt="Wiki" /></a>&nbsp;
  <a href="https://github.com/CyberGems/CyberSnap/blob/main/CHANGELOG.md"><img src="https://img.shields.io/badge/Notas_de_la_versi%C3%B3n-475569?style=flat-square" alt="Notas de la versión" /></a>
</p>

---

<div align="center">

### Captura, edita y comparte capturas, grabaciones, OCR, códigos QR y colores en una ventana.

</div>

<p align="center">
  <a href="https://cybergems.org/es/apps/cybersnap/">
    <img src="https://cybergems.org/featured/cybersnap-es.webp" alt="Vista destacada de CyberSnap en escritorio" width="840" />
  </a>
</p>

---

## 📑 Índice

- [👋 Introducción](#-introducción)
- [🖼️ Capturas](#️-capturas)
- [📸 ¿Por qué CyberSnap?](#-por-qué-cybersnap)
- [✨ Funciones principales](#-funciones-principales)
- [⬇️ Instalación](#️-instalación)
- [🧭 Cómo usar la app](#-cómo-usar-la-app)
- [🛠️ Stack tecnológico y arquitectura](#️-stack-tecnológico-y-arquitectura)
- [⌨️ Atajos de teclado](#️-atajos-de-teclado)
- [⭐ Dale una estrella a CyberSnap](#-dale-una-estrella-a-cybersnap)
- [❤️ Donar](#️-donar)
- [📄 Licencia](#-licencia)
- [❓ Preguntas frecuentes](#-preguntas-frecuentes)
- [🔗 Ver también](#-ver-también)

<details>
<summary><strong>🔗 Enlaces relacionados (fuera de este README)</strong></summary>

- 🌐 [CyberSnap en la web](https://cybergems.org/es/apps/cybersnap/) — resumen, descarga y guía de SmartScreen
- 📚 [Documentación y FAQ — Wiki](https://github.com/CyberGems/CyberSnap/wiki/Home-es) — solución de problemas y guías detalladas
- 💾 [Releases](https://github.com/CyberGems/CyberSnap/releases) — instaladores, versiones portátiles y changelog
- 🟣 [Suite CyberGems](https://github.com/CyberGems) — todas las apps de código abierto

</details>

---

## 👋 Introducción

Una captura suele necesitar cuatro herramientas: una para tomarla, otra para anotarla, otra para leer el texto que contiene y otra para subirla. CyberSnap hace todo eso en una sola ventana. Captura un área, una ventana, la pantalla completa, una página larga con desplazamiento o la misma región que la última vez, y graba MP4 o GIF cuando una imagen no basta. Anota sobre el overlay o abre el editor completo para formas, texto, reglas y marcos. El OCR extrae el texto de la imagen y lo traduce, el QR lee códigos, Zoom amplía la pantalla bajo el puntero para que captures una región de la vista aumentada, Pin mantiene una referencia sobre tu trabajo y el selector de color lee cualquier píxel. Las capturas anteriores van a una galería local que puedes buscar por las palabras que contienen, y pueden salir directas a FTP, SFTP, S3, ImgBB, Imgur, un webhook o CyberSnap Share. Construido con **.NET 10** y **WPF**.

*Gratuito y de código abierto (GPL-3.0-only): sin anuncios, sin rastreo, sin telemetría y sin SDK de analítica. Solo disfrútalo.*

- **Privacidad:** consulta [PRIVACY.es.md](PRIVACY.es.md). CyberSnap no envía tus datos por su cuenta. Las únicas conexiones automáticas están listadas ahí y ninguna contiene datos personales.

> 🌐 La interfaz admite varios idiomas. Consulta [Idiomas y localización](https://github.com/CyberGems/CyberSnap/wiki/Languages-and-Localization-es) para ver la lista actual y cómo cambiarlos.

---

## 🖼️ Capturas

<p align="center">
  <img src="./docs/screenshots/main-es.png" alt="Superposición de captura de CyberSnap con barra flotante de anotaciones, flechas, recuadro, regla y barra de confirmación" />
</p>
<p align="center"><em>Superposición de selección y anotaciones en pantalla con flechas, un recuadro, medidas de regla y controles de confirmación.</em></p>

<p align="center">
  <img src="./docs/screenshots/editor-es.png" alt="Editor de anotaciones de CyberSnap mostrando herramientas laterales, paleta de colores, reglas y anotaciones vectoriales con pasos, resaltado, flecha y texto" />
</p>
<p align="center"><em>Editor de anotaciones completo con formas vectoriales, flechas, resaltado, pasos numerados, etiquetas de texto, reglas y opciones de exportación.</em></p>

Consulta la galería completa de capturas en [cybergems.org](https://cybergems.org/es/apps/cybersnap#capturas).

---

## 📸 ¿Por qué CyberSnap?

La mayoría de las herramientas de captura hacen muy poco o esconden funciones detrás de un pago. CyberSnap te da **captura, edición y compartir de grado profesional**, incluidas herramientas vectoriales, OCR de alta velocidad, grabación de pantalla y un selector de color, todo en un paquete gratuito y de código abierto con un diseño pulido y moderno.

| Necesidad | Solución |
|---|---|
| Captura cualquier cosa | Área, ventana, pantalla completa, captura con desplazamiento, grabación MP4/GIF |
| Edita y anota | Editor completo con formas, texto, reglas, colores y marcos |
| Extrae texto de imágenes | OCR multilingüe de Windows + traducción integrada |
| Encuentra capturas pasadas | Índice SQLite local con búsqueda de texto completo en el contenido de OCR |
| Exportación a múltiples destinos | FTP, SFTP, S3, ImgBB, Imgur, Webhook o CyberSnap Share |
| Trabaja eficientemente | Atajos configurables, widget flotante, inicio automático, bandeja del sistema |

---

## ✨ Funciones principales

### 📷 Captura
- **Widget de captura flotante**: captura Área, Pantalla, Ventana o Repetir, inicia grabaciones, abre herramientas y accede a Galería o Editor. **Más → Widget** permite ocultar cada sección opcional. El panel ajusta su tamaño y recuerda tus preferencias. [Guía del widget](https://github.com/CyberGems/CyberSnap/wiki/Capture-Widget-es)
- **Monitores del widget**: elige **Seguir monitor activo** (predeterminado), **Seguir cursor** para cambiar de pantalla sin clic o un monitor fijo. El widget se oculta en la pantalla que muestra una aplicación a pantalla completa. Su menú **Más** agrupa las preferencias de portapapeles, resultados, cursor y recortador por modo.
- **Autocopia independiente**: elige por separado qué enviar al portapapeles para capturas normales, capturas con desplazamiento, OCR, QR/códigos de barras, MP4, GIF y colores. Las capturas normales y con desplazamiento tienen preferencias de vista previa independientes. Los presets de imágenes conservan las preferencias de portapapeles y vista previa de las capturas con desplazamiento. OCR, QR y el selector de color mantienen su ventana de resultados habilitada al desactivar la autocopia.
- **Modos de captura flexibles**: área, ventana activa, pantalla completa y captura con desplazamiento (páginas largas cosidas en una sola imagen)
- **Grabación de pantalla**: graba en MP4 o GIF. La barra se prepara mientras seleccionas el área y aparece en su posición final al soltar. El recortador ofrece pestañas con recorte y reproducción independientes, tira de fotogramas, forma de onda y cortes precisos.
- **Herramientas de precisión**: guías de cruz, lupa de captura y detección inteligente de ventanas
- **Captura con desplazamiento**: cose automáticamente páginas largas con desplazamiento en una sola imagen
- **Fondo de Vista previa**: alterna el damero junto al zoom o abre el botón adyacente **Fondo sólido y margen** para elegir un color. El selector admite HEX, RGB, HSV, paletas y cuentagotas, con la acción **Predeterminado** para recuperar el color del tema. Los colores se recuerdan por separado para las paletas clara y oscura, incluido Gris, y se comparten entre pestañas y sesiones. Cambiar solo el fondo conserva la transparencia de la imagen.
- **Delineado de captura**: añade desde Vista previa un delineado de color y grosor configurable, de 1–32 píxeles de salida. Crece por fuera de la captura y se conserva al copiar y guardar. Cada pestaña mantiene sus ajustes; las nuevas capturas recuperan la última elección guardada. Restablecer y Aceptar permanecen visibles en el picker al desplazar el contenido con DPI alto.
- **Margen de captura**: añade 1–256 píxeles de salida por lado con el color del fondo sólido. El margen queda por fuera del delineado y se incluye al copiar y guardar. Cada pestaña mantiene su tamaño de margen; las dimensiones finales incluyen escala de salida, delineado y margen.
- **Acciones de Vista previa**: el menú Más permite copiar la ruta del archivo existente de la pestaña activa o enviar una copia a Paint con su escala, delineado y margen. Vista previa recuerda si estaba maximizada y reproduce el sonido de captura una sola vez al cerrar varias pestañas juntas. Las ventanas estrechas mantienen la captura junto al panel de acciones y Ajustar contiene incluso capturas muy anchas o altas.
- **Pegar en el Explorador**: copia una imagen desde Vista previa o Galería, o el lienzo del Editor con sus cambios actuales, para pegarla como archivo. El portapapeles también conserva la imagen para las aplicaciones compatibles.

### ✏️ Editor de anotaciones
- **Lienzo enriquecido**: formas, texto, pegado de imágenes, reglas, colores personalizados y marcos
- **Apertura automática**: se abre automáticamente después de cada captura (configurable)
- **Deshacer/rehacer**: límite de historial configurable (1–200 pasos)
- **Tiradores de redimensionado**: escala el contenido o extiende el lienzo
- **Modo de desplazamiento**: con bloqueo de objetos opcional

### 🔤 OCR y traducción
- **OCR multilingüe**: extrae texto de imágenes con el motor Windows OCR y los idiomas de reconocimiento instalados en el sistema
- **Resultados con pestañas**: agrupa los resultados sucesivos de OCR y QR/códigos de barras en sus respectivas ventanas
- **Detección automática de idioma**: basada en el idioma de visualización de Windows
- **Traducción integrada**: traduce el texto extraído con OCR con idiomas de origen/destino configurables
- **Búsqueda local**: búsqueda de texto completo en todo el contenido de OCR de tu historial de capturas

### 📊 Galería e historial
- **Historial persistente**: capturas, texto de OCR, códigos, videos, GIF y colores con retención configurable por antigüedad (1 día a 3 meses) y límites de número de capturas
- **Ventana independiente**: abre la Galería sin abrir el Editor
- **Pestañas de categoría**: Todo, Imágenes, Videos y GIFs, Texto, Colores y Códigos con insignias de recuento, grupos de fechas colapsables y desplazamiento infinito
- **Búsqueda**: búsqueda de texto completo en texto OCR y nombres de archivo con filtros Nombre, OCR y Exacto, más Actualizar índice
- **Selección y lotes**: selección múltiple con Ctrl+clic o Mayús+clic, Seleccionar todo para el filtro actual y copiar, eliminar o exportar en lote
- **Acciones al hacer clic**: elige en Configuración → Galería qué hace un clic en una miniatura: abrir en el editor (recortador para videos y GIF), copiar al portapapeles (predeterminado) o abrir en el visor predeterminado. Con clic derecho tienes acciones contextuales como Abrir con aplicaciones de Office o el selector del sistema, Extraer texto, Compartir y Mostrar en carpeta.
- **Indexación automática**: índice local SQLite con fuentes de búsqueda configurables

### 📤 Subida y compartición
- **7 destinos**: FTP, SFTP, compatible con S3, ImgBB, Imgur, Webhook o CyberSnap Share
- **Credenciales cifradas**: almacenamiento protegido por el SO (DPAPI de Windows) para las credenciales de los proveedores de subida
- **Formato configurable**: PNG o JPEG con control de calidad
- **Acciones posteriores a la subida**: abre la URL en el navegador tras una subida exitosa

### 🛠️ Herramientas
- **Selector de color**: muestrea cualquier color de la pantalla con vista de detalle HEX/RGB/HSL y copia por fila
- **Regla**: herramienta de medición en pantalla
- **Escáner de códigos de barras / QR**: escanea códigos de forma independiente o sobre una captura
- **Zoom**: congela el monitor bajo el puntero a 2×, desplázate con el mouse y amplía entre 1.25× y 4× con la rueda o `+` / `-`. Pulsa `C` o tu atajo de captura para seleccionar una región de la vista ampliada y ajustarla o anotarla en la confirmación habitual. `Enter` abre la confirmación con la vista completa seleccionada. Cancelar devuelve al mismo nivel y encuadre de Zoom. Las capturas confirmadas respetan tus preferencias de guardado, portapapeles, Editor, Galería y Vista previa opcional. `Ctrl+C` copia la vista, `Ctrl+S` la guarda y `Esc` o clic derecho sale. Disponible en la barra de captura, tray, widget y mediante un atajo global configurable. Configuración → Herramientas → Zoom permite ajustar la ampliación inicial, suavizado, animación y barra de ayuda opcional. La barra de ayuda opcional muestra los atajos para copiar o guardar directamente y las flechas para cambiar el zoom.
- **Fijar en pantalla (Pin)**: mantén referencias temporales de imágenes sobre otras ventanas. Parte de una región (con confirmación y anotaciones), portapapeles, archivo, Vista previa, Galería, widget o barra de captura. El botón de la barra reutiliza la imagen congelada y permite seleccionar, ajustar, anotar y confirmar para fijarla directamente. Arrastra entre monitores, amplía con la rueda o `+` / `-`, cambia la opacidad con `Ctrl` + rueda o su menú y copia el original con `Ctrl+C`. Clic central o `0` restablece zoom y opacidad; `Esc` cierra la referencia enfocada. Al pasar el mouse aparecen copiar, opciones y cerrar; clic derecho permite guardar, abrir en el Editor o ir a los ajustes. Configura escala, suavizado, siempre visible, inclusión en capturas, sombra, borde y atajo en Configuración → Herramientas → Pin. Sombra y borde están activados por defecto; el borde al pasar el mouse se conserva aunque desactives el borde normal. Las referencias son temporales y no se guardan automáticamente en Galería.
  La importación conserva los colores de paleta, la conversión CMYK y la transparencia de imágenes TIFF con canales de 16 bits. Los GIF animados se fijan como una imagen estática de su primer fotograma. Las imágenes dañadas o no compatibles muestran un error claro.

### 🖥️ Integración con el escritorio
- **Bandeja del sistema**: se ejecuta en segundo plano con menú contextual personalizado
- **Atajos configurables**: capturas de área, centro, pantalla completa, ventana, desplazamiento y repetición, grabación de pantalla, más un atajo global por herramienta (OCR, selector de color, QR, Regla, Zoom y Pin), visible también en los tooltips de la barra de captura. Se conservan las asignaciones existentes.
- **Ventana de atajos de teclado**: pulsa `Ctrl+/` desde el editor o las ventanas con barra de título compartida, o elige **Atajos de teclado** en los menús **Ayuda** de la app, para buscar atajos agrupados por contexto; la ventana permanece abierta junto a otras ventanas de CyberSnap.
- **Inicio automático**: se inicia al iniciar sesión en Windows
- **Actualizaciones**: aviso flotante identificado con el nombre de la app y todas las novedades en un panel desplazable, omisión por versión y descarga manual. Los botones compactos de flecha del widget y el menú de la bandeja lo vuelven a abrir. La edición instalada puede reiniciarse para actualizar y la edición portátil descarga un ZIP. El aviso identifica también la versión instalada.
- **Configuración rápida**: asistente de 3 pasos del primer uso para idioma, apariencia, atajo principal y guardado tras la captura
- **Copias de seguridad automáticas**: Configuración → Respaldo y Datos protege la configuración y los logros al iniciar, diariamente (predeterminado), semanalmente o mensualmente. Permite elegir carpeta, conservar entre 1 y 50 copias verificadas (3 de forma predeterminada), crear, restaurar o eliminar copias. Los respaldos pendientes se crean al abrir CyberSnap. Antes de restaurar se crea una copia de recuperación y se conservan las credenciales y preferencias de respaldo actuales. No incluye capturas ni grabaciones; se excluyen las claves API y contraseñas.
- **Progreso de logros**: consulta cuándo comenzó el seguimiento, reinícialo para comenzar de nuevo y conserva el progreso separado de la configuración general. El historial existente se migra una sola vez.
- **Gestión de respaldos**: Copias de seguridad automáticas muestra el nombre, fecha, tamaño y acciones para restaurar o eliminar cada archivo. Los nombres usan hora local, por ejemplo `CyberSnap-backup-2026-10-20_07-39-11.json`, con sufijos cortos solo si coinciden. La exportación e importación JSON se agrupan en Copia de seguridad manual.

### 🎨 Personalización
- **Búsqueda en Configuración**: Busca desde la barra lateral al abrir Configuración. Ctrl+F vuelve al campo y el clic derecho abre los comandos de edición del tema.
- **Guía de la bandeja**: El consejo inicial muestra cómo arrastrar el icono desde el área de iconos ocultos hasta la barra de tareas, con una guía estática si las animaciones de Windows están desactivadas.
- **6 idiomas + Automático**: inglés, español, alemán, francés, italiano y portugués (Brasil) con cobertura completa de claves. La redacción en alemán, francés, italiano y portugués sigue pendiente de revisión por hablantes nativos. Automático sigue el idioma de visualización de Windows.
- **3 temas + Sistema**: CyberSnap, Gris y Claro, más Sistema para seguir a Windows (CyberSnap si está en oscuro, Claro si está en claro). Gris incluye un damero neutro y colores a juego en el Selector de color y la Regla.
- **10 tintes de acento**: elige Cian, Azul, Violeta, Fucsia, Rosa, Rojo, Coral, Ámbar, Verde o Plata en Configuración → General → Interfaz. Los tintes recolorean ventanas, editor, Galería, widget, barra de grabación, vista previa y ventanas de resultados, con tonos ajustados para cada tema; Plata ofrece un aspecto gris monocromo.
- **Escala de interfaz ajustable**: adapta a cualquier pantalla
- **Monitores con distintas escalas**: Configuración y Galería se abren centradas en el monitor elegido, y los avisos respetan la posición configurada desde que aparecen

---

## ⬇️ Instalación

### Instalar

Instala con **WinGet** (Windows Package Manager), el gestor de paquetes oficial de Windows:

```powershell
winget install --id CyberGems.CyberSnap --exact --source winget
```

El paquete se instala para el usuario actual sin permisos de administrador, igual que el instalador Inno Setup. Actualízalo con `winget upgrade --id CyberGems.CyberSnap --exact`, comprueba sus datos con `winget show --id CyberGems.CyberSnap --exact` o desinstálalo con `winget uninstall --id CyberGems.CyberSnap --exact`.

WinGet publica cada versión tras una revisión de moderación, así que el catálogo puede ir por detrás del último lanzamiento de GitHub; usa [Releases](https://github.com/CyberGems/CyberSnap/releases/latest) si necesitas la compilación más reciente de inmediato.

WinGet no adopta una copia que instalaste a mano, así que `winget upgrade` no puede actualizarla. Para pasar a WinGet, desinstala primero la copia manual y después ejecuta el comando `winget install` de arriba. La configuración, la Galería y el historial quedan en tu perfil de usuario y se conservan.

Descarga el [instalador de Inno Setup](https://github.com/CyberGems/CyberSnap/releases/latest) y sigue el asistente. El instalador registra las asociaciones de archivos `.csnp`, crea accesos directos y ofrece iniciar con Windows.

Si CyberSnap está abierto al desinstalarlo, elige **Salir** en el menú del icono de la bandeja y luego **Reintentar** en el desinstalador. El aviso aparece antes de eliminar los archivos del programa.

Desde la versión 1.20.1, CyberSnap se instala para el usuario actual en `%LocalAppData%\Programs\CyberSnap` sin solicitar permisos de administrador. Los accesos directos, las asociaciones de archivos y el inicio automático se aplican a ese usuario. Si antes instalaste CyberSnap para todos los usuarios en Program Files, desinstala esa copia antes de cambiar al instalador por usuario; este no actualiza la instalación de equipo en su ubicación anterior.

El instalador y el [zip portable](https://github.com/CyberGems/CyberSnap/releases/latest) funcionan por sí solos:

- **.NET Desktop Runtime** está dentro de `CyberSnap.exe`. Instalar .NET por separado solo es necesario cuando compilas CyberSnap desde el código fuente.
- **FFmpeg** son los archivos `ffmpeg.exe` y `ffprobe.exe` situados junto a `CyberSnap.exe`. Los usan la grabación MP4, la codificación GIF, el recortador de vídeo y las formas de onda de audio. No necesitas instalar FFmpeg tú mismo, ni añadirlo al `PATH`.

Si Windows muestra **«You must install .NET Desktop Runtime to run this application»** para `CyberSnap.exe`, esa copia se compiló sin el runtime incluido. `dotnet build` produce ese tipo de ejecutable, y también un publish que omite `--self-contained true`. En un PC que ya tiene el .NET 10 Desktop Runtime, ambas copias arrancan, así que el runtime faltante solo se muestra en una máquina limpia. La build de release se comprueba para confirmar el runtime incrustado antes de empaquetarse. Los detalles de los archivos FFmpeg, su licencia y cómo reemplazarlos están en [third-party/ffmpeg/README.md](third-party/ffmpeg/README.md).

### 🛡️ Windows SmartScreen

Windows puede mostrar un aviso de SmartScreen la primera vez que ejecutas el instalador de CyberSnap: esta es una app de hobby sin firmar, así que Windows aún no ha construido reputación para el archivo. Esto es esperado; el código fuente es público para que puedas inspeccionar exactamente qué hace. Lo mismo puede ocurrir al lanzar la versión portable.

Para continuar:

<details>
<summary><strong>Cómo ejecutar el instalador (paso a paso)</strong></summary>

Windows muestra este aviso para cualquier instalador sin un certificado de firma de código de pago; no significa que el archivo sea inseguro. No hagas clic en "No ejecutar":

1. Ejecuta el instalador `CyberSnap-Setup.exe`. Windows puede mostrar el diálogo azul "Windows protegió tu PC".

![Aviso de Windows SmartScreen](https://cybergems.org/branding/smartscreen-warning.svg)

2. Haz clic en el pequeño enlace **Más información**. El diálogo expandido muestra tu instalador: `CyberSnap-Setup.exe`.

![Diálogo de SmartScreen tras Más información](https://cybergems.org/branding/smartscreen-runanyway.svg)

3. Haz clic en **Ejecutar de todos modos**. El instalador arranca con normalidad.

Puedes verificar el archivo de forma independiente: compara el SHA con el release de GitHub, escanéalo en VirusTotal o compila desde el código fuente. Más detalles: [guía de SmartScreen en el sitio web](https://cybergems.org/es/download#smartscreen).

</details>

---

## 🧭 Cómo usar la app

CyberSnap no tiene ventana principal: vive en la **bandeja del sistema**, con un **Widget de captura** flotante para acceder rápido.

1. Pulsa `Alt+Shift+A` (el atajo predeterminado de Selección de área) o haz clic en el widget y arrastra un rectángulo.
2. Copia el resultado directamente al portapapeles o ábrelo en el **Editor de anotaciones** para añadir flechas, texto y formas.
3. Recupera capturas anteriores desde la **Galería**, con búsqueda por las palabras que el OCR leyó dentro de ellas.

Las capturas se apilan como pestañas en la vista previa, así que puedes tomar varias seguidas sin parar. Con clic derecho en el icono de la bandeja accedes a OCR, QR, el selector de color, Zoom, Fijar en pantalla y **Salir**; al salir se desactivan los atajos y el widget, porque no existe «minimizar a la bandeja». Solo Selección de área trae un atajo predeterminado: asigna los demás en **Configuración → Teclado**.

Consulta [¿Cómo se usa CyberSnap?](https://github.com/CyberGems/CyberSnap/wiki/How-Do-You-Use-es) para ver ejemplos cotidianos y las guías completas.

---

## 🛠️ Stack tecnológico y arquitectura


### Requisitos del sistema

| Requisito | Mínimo |
|---|---|
| **Sistema operativo** | Windows 10 versión 2004 (compilación 19041) o posterior |
| **Arquitectura** | x64 |
| **Procesador** | Doble núcleo a 2 GHz o equivalente |
| **Memoria** | 4 GB |
| **Espacio en disco** | ~500 MB más espacio para capturas |
| **Entorno de ejecución** | Runtime de escritorio .NET 10 incluido |
| **Privilegios** | Usuario estándar |

- **Plataforma:** Windows 10 (compilación 19041) o posterior. El instalador y el paquete portable publicados son x64.
- **Framework:** .NET 10 + WPF (alto DPI PerMonitorV2). El instalador y el [zip portable](https://github.com/CyberGems/CyberSnap/releases/latest) incluyen el .NET Desktop Runtime necesario.
- **Grabación:** FFmpeg 9.0.2 essentials (`ffmpeg.exe` y `ffprobe.exe`, con libx264), incluidos junto a la app con sus archivos de licencia y aviso. Ver [third-party/ffmpeg/README.md](third-party/ffmpeg/README.md).
- **Base de datos:** SQLite (historial local e índice de búsqueda)
- **Captura:** DirectX mediante Vortice.Direct2D1 / Vortice.Direct3D11
- **OCR:** Windows OCR (Windows.Media.Ocr)
- **Códigos de barras:** ZXing.Net
- **Instalador:** Inno Setup

```
CyberSnap/
├── src/
│   ├── CyberSnap/              App principal (WPF, punto de entrada)
│   │   ├── App.xaml/.cs        Definición de la aplicación y entrada principal
│   │   ├── Capture/            Captura, superposición, grabación, captura con desplazamiento
│   │   ├── Services/           Servicios de lógica de negocio
│   │   │   ├── Upload/         Proveedores de subida (FTP, SFTP, compatible con S3, ImgBB, Imgur, Webhook, CyberSnap Share)
│   │   │   ├── History/        Gestión del historial
│   │   │   ├── HotkeyService.cs
│   │   │   ├── OcrService.cs
│   │   │   ├── TranslationService.cs
│   │   │   └── SettingsService.cs
│   │   ├── UI/                 Ventanas y controles
│   │   │   ├── Editor/         Editor de anotación
│   │   │   ├── Settings/       Ventana de configuración
│   │   │   ├── History/        Ventana de galería/historial
│   │   │   └── Share/          Diálogos para compartir
│   │   ├── Localization/       6 archivos de idioma JSON
│   │   ├── Models/             Modelos de datos
│   │   ├── Helpers/            Ayudantes de utilidad
│   │   └── Native/             Interop nativo
│   └── CyberSnap.AppModel/     Modelos compartidos y esquemas de configuración
├── scripts/                    Comprobaciones de release, descarga de FFmpeg incluido, helper de clave de subida
├── third-party/ffmpeg/         Qué build de FFmpeg se incluye y por qué
├── CyberSnap.iss               Script del instalador Inno Setup
└── CyberSnap.sln               Solución
```

### Compilar desde el código fuente (desarrolladores)

Solo necesario si quieres modificar CyberSnap o compilarlo tú mismo; los usuarios normales pueden omitir esta sección.

#### Requisitos previos

.NET 10 SDK, Windows 10 SDK (10.0.19041.0+), Visual Studio 2026 o la CLI `dotnet`

Para probar cambios locales, elige **Salir** en el menú de CyberSnap en la bandeja y ejecuta este comando desde la raíz del repositorio.

```powershell
./scripts/Start-Dev.ps1
```

Esto compila Debug de forma incremental y abre el mismo ejecutable de `bin/Debug` que usa `dotnet run`. Al conservar su ruta, Windows puede reutilizar tu preferencia de visibilidad del icono en la bandeja. Abrir el ejecutable directamente conserva PerMonitorV2 en equipos con monitores de distintas escalas.

Usa `./scripts/Start-Dev.ps1 -Packaged` para ejecutar la compilación Release x64 con .NET Desktop Runtime y FFmpeg incluidos. Usa `-PrepareOnly` para preparar ese paquete sin abrir la aplicación.

Para preparar el paquete de release en `publish-win64`, ejecuta `./scripts/Publish-CyberSnap.ps1`.

Compila el instalador con [Inno Setup](https://jrsoftware.org/isinfo.php) 6.3 o posterior ejecutando `scripts/Build-Installer.ps1` con `-AppVersion` (una versión numérica o una etiqueta con prefijo `v`). El script rechaza los avisos del compilador, verifica la versión numérica del archivo instalador y también se usa en CI. `CyberSnap.iss` empaqueta lo que haya en `publish-win64`, incluidos `ffmpeg.exe` y `ffprobe.exe`.

Los detalles de release, CI y sincronización de los iconos del About están en la [guía para mantenedores](docs/maintainers.es.md).

### 🌍 Ayuda a traducir

¿Encontraste una redacción mejor o un error en una traducción? Abre un pull request contra el catálogo de un idioma en este repositorio. Cambia solo el valor traducido, usa un pull request por idioma y ejecuta la verificación de localización antes de enviarlo. Consulta la [guía de traducciones](https://cybergems.org/es/translations/) o la [ruta del catálogo y el comando](https://github.com/CyberGems/CyberSnap/wiki/Languages-and-Localization-es).

### 🤝 Contribuir

Las contribuciones son bienvenidas. Abre un issue describiendo el cambio antes de empezar trabajos grandes y envía pull requests contra la rama principal.

### 🙏 Agradecimientos

Originalmente hace un fork de [OddSnap](https://github.com/jasperdevs/odd-snap) de [jasperdevs](https://github.com/jasperdevs). Desde entonces, CyberSnap ha sido reescrito y ampliado extensamente por [CyberGems](https://cybergems.org/es/).

Este proyecto también se construye sobre componentes de código abierto como ZXing, SQLite, FFmpeg, x264 e Inno Setup, gracias a sus autores y mantenedores. Los binarios de FFmpeg incluidos con CyberSnap son la build essentials GPLv3 documentada en [third-party/ffmpeg/README.md](third-party/ffmpeg/README.md). <!-- license-check: allow -->

---

## ⌨️ Atajos de teclado

Pulsa `Ctrl+/` en el editor de anotaciones o en cualquier ventana estándar con la barra de título compartida, o elige **Atajos de teclado** en cualquier menú **Ayuda**, incluido Configuración, para abrir la ventana independiente **Guía de atajos de teclado de CyberSnap**. Reúne los atajos globales y los de captura, grabación, editor, vista previa, Galería y recortador; la búsqueda ignora mayúsculas y acentos y coincide con términos en grupos, acciones y teclas, y el botón **Configuración de teclas** del pie abre Configuración → Teclado.

Las capturas, la grabación y las herramientas exponen atajos globales configurables en **Configuración → Teclado**. Cada herramienta tiene una sola asignación, compartida con la barra de captura. Solo Selección de área trae uno por defecto:

| Acción | Atajo predeterminado |
|---|---|
| Selección de área | `Alt+Shift+A` |
| Desde el centro | Sin asignar |
| Captura de pantalla completa | Sin asignar |
| Ventana activa | Sin asignar |
| Captura con desplazamiento | Sin asignar |
| Repetir última área | Sin asignar |
| Grabador de pantalla (MP4) | Sin asignar |
| Grabador de pantalla (GIF) | Sin asignar |
| OCR | Sin asignar |
| Selector de color | Sin asignar |
| QR y códigos de barras | Sin asignar |
| Regla | Sin asignar |
| Zoom | Sin asignar |
| Fijar en pantalla | Sin asignar |

Durante la captura, `Tab` / `Shift+Tab` recorre los botones visibles de la barra; `Espacio` activa el botón enfocado y `Enter` confirma la captura. Los atajos de anotación y los controles de confirmación actúan en su propia etapa: por ejemplo, `R` reintenta y `P` alterna Vista previa durante la confirmación.

Durante la confirmación, el logo de la barra de anotaciones y Más → **Anotar y confirmar** abren ayuda contextual para captura, Pin y Zoom. La guía explica cómo ajustar el recorte, anotar y finalizar, con atajos e instrucciones que corresponden a la etapa actual y a la visibilidad de la barra de anotaciones.

Las anotaciones de captura y el Editor pueden compartir atajos locales, incluido `F6` para Dibujo libre. Se detectan asignaciones duplicadas dentro de cada etapa; las herramientas y los atajos de vista del Editor comparten una etapa. Los atajos globales se siguen comprobando contra ambas etapas.

Abre el editor de anotaciones directamente: `CyberSnap.exe --editor`

Para la referencia completa de atajos, consulta la [wiki de Atajos de teclado](https://github.com/CyberGems/CyberSnap/wiki/Keyboard-Shortcuts-es).

---

## ⭐ Dale una estrella a CyberSnap

¿Te sirve **CyberSnap**? Deja una ⭐ en GitHub para apoyar el desarrollo y ayudar a más personas a encontrarla.

<p align="center">
  <a href="https://github.com/CyberGems/CyberSnap">
    <img src="https://cybergems.org/media/star/cybersnap-star-es.gif" alt="Dale una estrella a CyberSnap en GitHub" width="680" />
  </a>
</p>

---

## ❤️ Donar

**CyberSnap** es 100% gratis y de código abierto. Si te resulta útil, por favor considera [donar](https://cybergems.org/es/donate) o [dar una estrella al repo en GitHub](https://github.com/CyberGems/CyberSnap) para apoyar el desarrollo continuo. [Lee la historia completa](https://cybergems.org/es/about/) del proyecto. ¡Gracias! 🙏

<p align="center">
  <a href="https://github.com/sponsors/CyberGems"><img src="https://img.shields.io/badge/Sponsor-GitHub-EA4AAA?style=for-the-badge&logo=githubsponsors&logoColor=white" alt="Patrocinar CyberGems en GitHub" /></a>
</p>

<p align="center">
  <a href="https://www.paypal.com/donate/?hosted_button_id=M4PY3UPJA5Y6Q"><img src="https://img.shields.io/badge/Donar-PayPal-0070BA?style=for-the-badge&logo=paypal" alt="Donar con PayPal" /></a>
</p>

<p align="center">
  <a href="https://ko-fi.com/cybergems"><img src="https://img.shields.io/badge/Apóyame_en_Ko--fi-FF5E5B?style=for-the-badge&logo=ko-fi&logoColor=white" alt="Apóyame en Ko-fi" /></a>
</p>

<p align="center">
  <a href="https://buymeacoffee.com/cybergems"><img src="https://img.shields.io/badge/Invítame_a_un_café-FFDD00?style=for-the-badge&logo=buy-me-a-coffee&logoColor=black" alt="Invítame a un café" /></a>
</p>

<div align="center">

<details>
<summary><b>Donaciones cripto (BTC, ETH, USDT, LTC, DOGE): haz clic para ver las direcciones</b></summary>

| Activo | Dirección | QR |
|---|---|---|
| **<img src="src/CyberSnap/Assets/Donate/btc.svg" width="18" height="18" alt="" />&nbsp;&nbsp;BTC** | <pre><code>bc1q5mxzz05nmvsheqzx7970euswta3fksxzcfzag4</code></pre> | <img src="src/CyberSnap/Assets/Donate/qr-btc.png" width="90" height="90" alt="QR de BTC" /> |
| **<img src="src/CyberSnap/Assets/Donate/eth.svg" width="18" height="18" alt="" />&nbsp;&nbsp;ETH** | <pre><code>0x79b703Ec0f77493679Fcd280aF3b983E20c580B8</code></pre> | <img src="src/CyberSnap/Assets/Donate/qr-eth.png" width="90" height="90" alt="QR de ETH" /> |
| **<img src="src/CyberSnap/Assets/Donate/usdt.svg" width="18" height="18" alt="" />&nbsp;&nbsp;USDT (ERC20 / BEP20)** | <pre><code>0x79b703Ec0f77493679Fcd280aF3b983E20c580B8</code></pre> | <img src="src/CyberSnap/Assets/Donate/qr-eth.png" width="90" height="90" alt="QR de USDT" /> |
| **<img src="src/CyberSnap/Assets/Donate/usdt.svg" width="18" height="18" alt="" />&nbsp;&nbsp;USDT (TRC20)** | <pre><code>TSVbSk1HSyZ1NprCnAYiw56ECwXgH887mD</code></pre> | <img src="src/CyberSnap/Assets/Donate/qr-usdt-tron.png" width="90" height="90" alt="QR de USDT TRC20" /> |
| **<img src="src/CyberSnap/Assets/Donate/ltc.svg" width="18" height="18" alt="" />&nbsp;&nbsp;LTC** | <pre><code>LWGnEHgcFCE2BRkzLnsdPDD8Y8ZeDK577X</code></pre> | <img src="src/CyberSnap/Assets/Donate/qr-ltc.png" width="90" height="90" alt="QR de LTC" /> |
| **<img src="src/CyberSnap/Assets/Donate/doge.svg" width="18" height="18" alt="" />&nbsp;&nbsp;DOGE** | <pre><code>DRJ8XKP6PiSZ2amMWDeBawkfD2Sy2WTBsy</code></pre> | <img src="src/CyberSnap/Assets/Donate/qr-doge.png" width="90" height="90" alt="QR de DOGE" /> |

> ⚠️ Envía solo el activo seleccionado en la red indicada. Usar la red incorrecta provocará la pérdida permanente de fondos.

</details>

</div>

---

## 📄 Licencia

CyberSnap se distribuye bajo la Licencia Pública General GNU v3.0 únicamente (SPDX: `GPL-3.0-only`). Consulta [`LICENSE`](LICENSE) para el texto completo.

Este proyecto usa asistentes de programación con IA. Consulta la [declaración de uso de IA](AI-DISCLOSURE.es.md).

Copyright (C) 2026 CyberGems

---

## ❓ Preguntas frecuentes

Para preguntas frecuentes, guías de solución de problemas e instrucciones detalladas de configuración, visita las [Preguntas frecuentes](https://github.com/CyberGems/CyberSnap/wiki/FAQ-es) o la [documentación en línea](https://cybergems.org/es/docs/cybersnap/FAQ).

---

<div align="center" style="background:#0D0F17; border:1px solid rgba(0,255,255,0.12); border-radius:12px; padding:28px 20px; margin-top:32px;">

### ¡Gracias por usar CyberSnap! 🎉

Creado por [**CyberGems**](https://cybergems.org/es/)

</div>
<p align="center">
  <a href="https://www.reddit.com/submit?url=https%3A%2F%2Fcybergems.org%2Fes%2Fapps%2Fcybersnap%2F&title=CyberSnap%3A%20herramienta%20de%20escritorio%20gratuita%20y%20de%20c%C3%B3digo%20abierto%20para%20Windows"><img src="https://img.shields.io/badge/Compartir_en_Reddit-FF4500?style=for-the-badge&logo=reddit&logoColor=white" alt="Compartir en Reddit" /></a>
  &nbsp;<a href="https://twitter.com/intent/tweet?text=CyberSnap%3A%20herramienta%20de%20escritorio%20gratuita%20y%20de%20c%C3%B3digo%20abierto%20para%20Windows&url=https%3A%2F%2Fcybergems.org%2Fes%2Fapps%2Fcybersnap%2F"><img src="https://img.shields.io/badge/Compartir_en_X-1DA1F2?style=for-the-badge&logo=x&logoColor=white" alt="Compartir en X" /></a>
  &nbsp;<a href="https://www.facebook.com/sharer/sharer.php?u=https%3A%2F%2Fcybergems.org%2Fes%2Fapps%2Fcybersnap%2F"><img src="https://img.shields.io/badge/Compartir_en_Facebook-1877F2?style=for-the-badge&logo=facebook&logoColor=white" alt="Compartir en Facebook" /></a>
  &nbsp;<a href="mailto:?subject=CyberSnap%3A%20herramienta%20de%20escritorio%20gratuita%20y%20de%20c%C3%B3digo%20abierto%20para%20Windows&body=CyberSnap%3A%20herramienta%20de%20escritorio%20gratuita%20y%20de%20c%C3%B3digo%20abierto%20para%20Windows%20https%3A%2F%2Fcybergems.org%2Fes%2Fapps%2Fcybersnap%2F"><img src="https://img.shields.io/badge/Compartir_por_Email-EA4335?style=for-the-badge&logo=gmail&logoColor=white" alt="Compartir por correo" /></a>
  &nbsp;<a href="https://t.me/share/url?url=https%3A%2F%2Fcybergems.org%2Fes%2Fapps%2Fcybersnap%2F&text=CyberSnap%3A%20herramienta%20de%20escritorio%20gratuita%20y%20de%20c%C3%B3digo%20abierto%20para%20Windows"><img src="https://img.shields.io/badge/Compartir_en_Telegram-26A5E4?style=for-the-badge&logo=telegram&logoColor=white" alt="Compartir en Telegram" /></a>
  &nbsp;<a href="https://www.linkedin.com/sharing/share-offsite/?url=https%3A%2F%2Fcybergems.org%2Fes%2Fapps%2Fcybersnap%2F"><img src="https://img.shields.io/badge/Compartir_en_LinkedIn-0A66C2?style=for-the-badge&logo=linkedin&logoColor=white" alt="Compartir en LinkedIn" /></a>
</p>

---

## 🔗 Ver también

Más aplicaciones gratuitas, de código abierto y con la privacidad primero de [**CyberGems**](https://github.com/CyberGems):

| App | Descripción |
|:---:|---|
| 🕐&nbsp;[**CyberClock**](https://github.com/CyberGems/CyberClock#readme) | Reloj de escritorio con analógico y digital, calendario, temporizador, cronómetro y módulo de relajación. |
| 📢&nbsp;[**CyberFeeds**](https://github.com/CyberGems/CyberFeeds#readme) | Lector RSS y Atom de alto rendimiento y local-first, creado para la velocidad, la privacidad y la lectura limpia. |
| 🚀&nbsp;[**CyberLauncher**](https://github.com/CyberGems/CyberLauncher#readme) | Lanzador de aplicaciones de Windows con esquinas calientes, programador, monitor de sistema y terminal integrada. |
| 💻&nbsp;[**CyberManager**](https://github.com/CyberGems/CyberManager#readme) | Gestor de tareas ligero y de alto rendimiento, virtualizado y nativo de NT, una potente alternativa al Administrador de Tareas. |
| 📝&nbsp;[**CyberNotes**](https://github.com/CyberGems/CyberNotes#readme) | App de notas centrada en la privacidad con texto enriquecido, carpetas, pestañas y almacenamiento local protegido con bcrypt. |
| ⚡&nbsp;[**CyberPaste**](https://github.com/CyberGems/CyberPaste#readme) | Gestor de portapapeles con la privacidad primero para texto, código, imágenes, HTML y archivos. |
| ⭐&nbsp;[**CyberTray**](https://github.com/CyberGems/CyberTray#readme) | Lanzador de bandeja de alto rendimiento con hotspots, monitoreo de sistema, gestor de procesos y una estantería con búsqueda de apps, archivos y enlaces. |
| 💫&nbsp;[**CyberViewer**](https://github.com/CyberGems/CyberViewer#readme) | Visor y editor de imágenes completo diseñado para usuarios casuales y avanzados. |
| 🛡️&nbsp;[**CyberWall**](https://github.com/CyberGems/CyberWall#readme) | Cortafuegos de Windows fácil de usar con reglas por aplicación en tiempo real gracias al motor kernel WFP. |

➡️ **[Todas las aplicaciones en cybergems.org](https://cybergems.org/es/)**
