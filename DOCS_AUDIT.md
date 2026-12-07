# Auditoría documental de CyberSnap

**Fecha:** 2026-12-07
**Alcance:** `C:/CyberGems/CyberSnap`, su wiki en `C:/CyberGems/CyberSnap.wiki` y la ficha de CyberSnap en `C:/CyberGems/_Website` (solo lectura).
**Naturaleza:** auditoría documental, sin cambios de código, sin abrir la app y sin aplicar correcciones.
**Repositorio:** rama `main`, HEAD `7620e8b4` ("Feature Annotations Editor as secondary screenshot in READMEs"). `git fetch --prune` ejecutado al inicio.
**Última release real:** `v1.28.0`, publicada el 2026-12-03 (`releases/latest`).
**Versión en `src/CyberSnap/CyberSnap.csproj`:** `1.28.0` (línea 15), que es lo que lee el badge dinámico del README.

---

## Método

1. `git fetch --all --prune` en CyberSnap y en la wiki; sin cambios locales pendientes.
2. Lectura de README EN/ES, CHANGELOG, PRIVACY EN/ES, AI-DISCLOSURE EN/ES, LICENSE, `CyberSnap.iss`, `Directory.Build.props`, `CyberSnap.sln`, `CyberSnap.csproj` y `AGENTS.md`.
3. Contraste con `LocalizationService.cs`, los seis catálogos `src/CyberSnap/Localization/*.json`, `CyberSnap.iss` y los doce workflows de `.github/workflows/`.
4. Lectura de los scripts de localización, del workflow y los manifiestos de WinGet, y de `../SUITE-I18N.md`.
5. Lectura de las 24 páginas de la wiki (EN/ES) y de las 22 capturas locales de `docs/screenshots/`.
6. Consulta a la API de GitHub para `releases/latest`, tags, assets y PRs de WinGet.
7. En `_Website`: lectura de `src/data/apps/cybersnap.json`, `public/suite.json`, `src/data/translation-status.json`, `src/data/suite-i18n.md`, `docs/screenshots.md`, `docs/screenshots-log.md` y las 22 imágenes de `public/screenshots/cybersnap/`. Sin escrituras.

Comprobaciones puntuales de código usadas como evidencia: `UpdateService.cs`, `TessdataService.cs`, `App.Updates.cs`, `AppSettings.cs`, `EditorForm.cs`, `AudioService.cs`, `VideoRecorder.cs`, `SettingsWindow.xaml`, `TrayIcon.cs`, `services/cybersnap-share/config.example.php`.

---

## Resumen de hallazgos

| ID | Prioridad | Tema | Estado |
|---|---|---|---|
| P-01 | Alta | PRIVACY afirma que se descargan idiomas OCR; la wiki y el código dicen lo contrario | Confirmado |
| P-02 | Alta | README no advierte de que de/fr/it/pt-BR no tienen revisor nativo | Confirmado |
| P-03 | Alta | Licencia visible como "GPLv3" frente al SPDX `GPL-3.0-only` que ya usa WinGet | Confirmado |
| P-04 | Media | AI-DISCLOSURE afirma que los checks corren "en cada push" | Confirmado |
| P-05 | Media | FAQ ofrece BMP como formato de exportación y omite PDF | Confirmado |
| P-06 | Media | FAQ sugiere "Abrir con CyberSnap" para imágenes, que no tienen integración de shell | Confirmado |
| P-07 | Media | PRIVACY invierte el orden y el estado real de los proveedores de traducción | Confirmado |
| P-08 | Media | FAQ dice que solo subida y traducción usan internet | Confirmado |
| P-09 | Media | `docs/screenshots-log.md` ya no describe las capturas publicadas; par EN/ES del recortador descuadrado | Confirmado |
| P-10 | Media | Wiki y FAQ citan "Settings → General → Startup"; la sección visible es "System" | Confirmado |
| P-11 | Baja | Caption de la captura principal menciona "freehand strokes" que la imagen no muestra | Confirmado |
| P-12 | Baja | Nombres de la ventana de ajustes: Settings, Configuration, Ajustes y Configuración en el mismo conjunto | Confirmado |
| P-13 | Baja | `Settings.md` titula la pestaña "Gallery (History Tab)" | Confirmado |
| P-14 | Baja | README.es conserva "Table of Contents" y "Related links (outside this README)" | Confirmado |
| P-15 | Media | CHANGELOG sin `[Unreleased]` y plantilla de release aún con notas de 1.28.0 | Necesita decisión |
| P-16 | Informativo | WinGet sigue en 1.25.1 (PR abierto) y no hay manifiesto publicado | Solo documentación |
| W-01 | Alta | Ficha web: `license` = "GPLv3" | Confirmado |
| W-02 | Media | `translation-status.json`: `nativeReview` = "unspecified" pese al aviso de la ficha | Confirmado |
| W-03 | Baja | Galería web: el editor va antes de la grabación y el caption repite "freehand" | Confirmado |

---

## Hallazgos confirmados

### P-01. PRIVACY promete descarga de idiomas OCR; no existe

**Prioridad:** Alta
**Archivo:línea:** `PRIVACY.md:15` y `PRIVACY.es.md:15`

**Cita EN:** "You can also download OCR languages from within the app."
**Cita ES:** "También puedes descargar idiomas de OCR desde la app."

**Evidencia:**
- `src/CyberSnap/Services/TessdataService.cs:12` define `private const string TessdataBaseUrl = "";` y no tiene ninguna llamada desde el resto del código (`grep TessdataService` solo devuelve su propia declaración).
- La wiki lo contradice de forma explícita en `OCR-and-Translation.md`, sección Supported Languages: "There are no language packs to download." El OCR usa los reconocedores instalados en Windows (`Windows.Media.Ocr`), y la app solo permite elegir entre ellos.
- La misma página de wiki es coherente con el código; PRIVACY es la fuente divergente.

**Propuesta EN:** "OCR uses the recognizer languages installed in Windows. CyberSnap does not download language packs; install additional Windows language features from Windows Settings if a language is missing."

**Propuesta ES:** "El OCR usa los idiomas de reconocimiento instalados en Windows. CyberSnap no descarga paquetes de idioma; si falta uno, instala la característica de idioma correspondiente desde Configuración de Windows."

**Riesgo:** una promesa de privacidad que describe una conexión que no existe, y una función que el usuario buscará sin encontrarla. Si en el futuro se reactiva la descarga, hay que documentar host, momento y desactivación.

---

### P-02. El README no aplica la salvedad de revisión nativa

**Prioridad:** Alta
**Archivo:línea:** `README.md:177` y `README.es.md:175`

**Cita EN:** "**6 Languages + Auto**: English, Spanish, German, French, Italian and Portuguese (Brazil) ship at full key coverage. Auto follows the Windows display language."
**Cita ES:** "**6 idiomas + Automático**: inglés, español, alemán, francés, italiano y portugués (Brasil) con cobertura completa de claves. Automático sigue el idioma de visualización de Windows."

**Evidencia:**
- `AGENTS.md` (Multilingual UI) exige: "German, French, Italian and Portuguese have no native reviewer on record. Treat their wording as unverified until a speaker revises it, and say so in the README rather than claiming they are reviewed."
- `Settings.md:35` ya lo dice ("their wording still awaits native-speaker review"), igual que la ficha web.
- Los catálogos están completos: 0 claves faltantes en de, fr, it, pt-BR frente a `en.json` (3351 claves cada uno). El problema no es la cobertura, sino la ausencia de la salvedad en el README.

**Propuesta EN:** "**6 Languages + Auto**: English, Spanish, German, French, Italian and Portuguese (Brazil) ship at full key coverage. German, French, Italian and Portuguese wording still awaits native-speaker review. Auto follows the Windows display language."

**Propuesta ES:** "**6 idiomas + Automático**: inglés, español, alemán, francés, italiano y portugués (Brasil) con cobertura completa de claves. La redacción en alemán, francés, italiano y portugués sigue pendiente de revisión por hablantes nativos. Automático sigue el idioma de visualización de Windows."

**Riesgo:** el README afirma más que la realidad verificable y contradice la regla interna de la suite y la propia página de ajustes.

---

### P-03. Licencia ambigua en el texto visible

**Prioridad:** Alta
**Archivo:línea:** `README.md:411`, `README.es.md:409`, `FAQ.md:15`, `FAQ-es.md:15`, `_Footer.md:1` y `_Website/src/data/apps/cybersnap.json:10`

**Cita EN (README):** "CyberSnap is distributed under the terms of the GNU General Public License v3.0."
**Cita EN (FAQ):** "CyberSnap is completely free and open source under the GPLv3 license."
**Cita web:** `"license": "GPLv3"`.

**Evidencia:**
- `LICENSE` es el texto canónico de GPLv3 sin cláusula "or any later version", por lo que el identificador correcto es `GPL-3.0-only`.
- Los manifiestos de WinGet ya declaran `License: GPL-3.0-only` (`winget-locale.yaml:9`), y el commit `dba03e86` ("Align winget manifest license with GPL-3.0-only") confirma esa decisión.
- "GPLv3" y "GNU GPL v3.0" no distinguen "only" de "or later", que es justo la ambigüedad que el SPDX existe para resolver.

**Propuesta EN (README, FAQ y footer):** "CyberSnap is distributed under the GNU General Public License v3.0 only (SPDX: `GPL-3.0-only`). See [`LICENSE`](LICENSE) for the full license text."

**Propuesta ES:** "CyberSnap se distribuye bajo la Licencia Pública General GNU v3.0 únicamente (SPDX: `GPL-3.0-only`). Consulta [`LICENSE`](LICENSE) para el texto completo."

**Propuesta badge:** cambiar `License-GPL--3.0` por `License-GPL--3.0--only`, o dejar el badge y añadir el SPDX en la sección License.

**Riesgo:** discrepancia entre lo que declara el paquete (WinGet, distribución) y lo que lee el usuario. Es la misma clase de hallazgo que se corrigió en las otras apps de la suite.

---

### P-04. "On every push" no coincide con los disparadores reales

**Prioridad:** Media
**Archivo:línea:** `AI-DISCLOSURE.md:10` y `AI-DISCLOSURE.es.md:11`

**Cita EN:** "Automated checks (builds, tests and repository conventions) run in CI on every push; they complement, not replace, human review."
**Cita ES:** "Las comprobaciones automatizadas (compilaciones, pruebas y convenciones del repositorio) se ejecutan en CI en cada push; complementan, pero no sustituyen, la revisión humana."

**Evidencia (triggers reales):**
- `ai-signature-check.yml`: solo `pull_request`.
- `release.yml`: solo tags `v*` y `workflow_dispatch`.
- `verify-installer.yml`: solo `workflow_dispatch`.
- `submit-winget.yml`: `release: published` y `workflow_dispatch`.
- `verify-capture-tools.yml` y `verify-suite-icons.yml`: `push` a `main` filtrado por rutas.
- `smoke.yml`, `installer-language-check.yml`, `readme-sync.yml`, `shortcut-check.yml`, `tray-tooltip-check.yml`: `push` y `pull_request`.

Es decir, hay checks en push, pero no todos, y el de firmas de IA solo corre en PRs. La afirmación absoluta no se sostiene.

**Propuesta EN:** "Automated checks (builds, tests and repository conventions) run in CI on pushes and pull requests, with additional gates for releases and installers; they complement, not replace, human review."

**Propuesta ES:** "Las comprobaciones automatizadas (compilaciones, pruebas y convenciones del repositorio) se ejecutan en CI en pushes y pull requests, con comprobaciones adicionales para releases e instaladores; complementan, pero no sustituyen, la revisión humana."

**Riesgo:** una declaración de transparencia que un lector puede refutar abriendo la carpeta de workflows.

---

### P-05. La FAQ anuncia exportación BMP y oculta PDF

**Prioridad:** Media
**Archivo:línea:** `FAQ.md:57-60` y `FAQ-es.md:57-60`

**Cita EN:** "What file formats can I export to? / **PNG** ... / **JPEG** ... / **BMP** — Uncompressed bitmap"

**Evidencia:**
- `EditorForm.cs:1240` usa el filtro `Portable Document Format (*.pdf)|*.pdf|PNG|*.png|JPEG|*.jpg`, y `EditorForm.cs:1293` repite PDF, PNG y JPEG.
- `EditorForm.Toolbar.cs:954` describe la exportación como ".png, .jpg or .pdf format".
- No aparece ninguna ruta de exportación BMP.

**Propuesta EN:** sustituir la lista por:
"- **PNG**: lossless, best quality
- **JPEG**: smaller files with adjustable quality
- **PDF**: single-page document export with page options"

**Propuesta ES:**
"- **PNG**: sin pérdida, mejor calidad
- **JPEG**: archivos más pequeños con calidad ajustable
- **PDF**: exportación a documento de una página con opciones de página"

**Riesgo:** el usuario busca una función inexistente y desconoce una que sí existe.

---

### P-06. "Open with CyberSnap" para imágenes no está registrado

**Prioridad:** Media
**Archivo:línea:** `FAQ.md:53` y `FAQ-es.md:53`

**Cita EN:** "- Right-click an image → **Open with CyberSnap**"

**Evidencia:**
- `Installation-and-Setup.md`, sección File Associations: "The installer registers only **`.csnp`** (CyberSnap projects) ... Image files get no shell integration."
- `CyberSnap.iss` solo registra `Software\Classes\.csnp` y `CyberSnap.Project`; no hay asociaciones de imagen.
- Lo que sí funciona es arrastrar y soltar o `CyberSnap.exe --editor "ruta"`, que la FAQ ya enumera en las otras dos viñetas.

**Propuesta EN:** eliminar esa viñeta y dejar: "Drag and drop the image onto the editor, run `CyberSnap.exe --editor \"path\\to\\image.png\"`, or open the editor and use Open / Paste / New canvas."

**Propuesta ES:** "Arrastra y suelta la imagen en el editor, ejecuta `CyberSnap.exe --editor \"ruta\\a\\imagen.png\"`, o abre el editor y usa Abrir, Pegar o Nuevo lienzo."

**Riesgo:** instrucción que falla para quien no tenga la app registrada a mano en "Abrir con".

---

### P-07. PRIVACY describe la traducción al revés

**Prioridad:** Media
**Archivo:línea:** `PRIVACY.md:15` y `PRIVACY.es.md:15`

**Cita EN:** "Translations contact `translation.googleapis.com` with `api.mymemory.translated.net` as fallback."
**Cita ES:** "La traducción contacta `translation.googleapis.com` con `api.mymemory.translated.net` como alternativa."

**Evidencia:**
- `AppSettings.cs:306`: `public int TranslationModel { get; set; } = 3; // 1 = Google, 3 = MyMemory (free web)`.
- El valor por defecto es MyMemory. Google solo se usa si el usuario aporta `GoogleTranslateApiKey` y cambia el proveedor (`TranslationService.cs:15-22`).
- Presentar Google como primera opción y MyMemory como reserva describe un flujo que la app no sigue de fábrica.

**Propuesta EN:** "Translation uses MyMemory (`api.mymemory.translated.net`) by default. If you add a Google Translate API key in Settings, requests go to `translation.googleapis.com` instead. CyberSnap only contacts a translation service when you press Translate."

**Propuesta ES:** "La traducción usa MyMemory (`api.mymemory.translated.net`) de forma predeterminada. Si añades una clave de la API de Google Translate en Configuración, las peticiones van a `translation.googleapis.com`. CyberSnap solo contacta un servicio de traducción cuando pulsas Traducir."

**Riesgo:** la declaración de privacidad atribuye a Google un tráfico que por defecto no ocurre, y oculta el proveedor real.

---

### P-08. La FAQ dice que solo subida y traducción necesitan internet

**Prioridad:** Media
**Archivo:línea:** `FAQ.md:191` y `FAQ.es.md:191`

**Cita EN:** "Yes. CyberSnap works fully offline. Only upload and translation features require internet access."
**Cita ES:** "Sí. CyberSnap funciona totalmente sin conexión. Solo las funciones de subida y traducción requieren acceso a internet."

**Evidencia:**
- `AppSettings.cs:579`: `AutoCheckForUpdates` es `true` por defecto.
- `App.Updates.cs:35-37`: 3 segundos después de arrancar, si el ajuste está activo, se consulta `https://api.github.com/repos/CyberGems/CyberSnap/releases/latest`.
- `PRIVACY.md` ya documenta esa conexión; la FAQ la omite y, al hacerlo, se contradice con la política.

**Propuesta EN:** "Yes. CyberSnap works offline. The automatic update check (on by default, about three seconds after startup), uploads and translation use the network; you can turn the update check off in Settings."

**Propuesta ES:** "Sí. CyberSnap funciona sin conexión. La comprobación automática de actualizaciones (activada por defecto, unos tres segundos después de arrancar), las subidas y la traducción usan la red; puedes desactivar la comprobación en Configuración."

**Riesgo:** la FAQ promete un comportamiento offline más estricto que el real, precisamente en la página que enlaza a PRIVACY.

---

### P-09. El registro de capturas ya no describe lo publicado

**Prioridad:** Media
**Archivo:línea:** `_Website/docs/screenshots-log.md:19-20`, `:92-93`

**Cita (fila principal EN):** "| CyberSnap | Principal (Overlay) | EN | 1.25.1 | dark | 100% (1520x900) | 2026-11-27 | ... | 144.1 KB |"

**Evidencia:**
- Las capturas `docs/screenshots/main-en.png` y `main-es.png` se regeneraron el **2026-12-07** (commit `05e7de8a`, "Update main capture screenshots with CyberGems desktop backdrop"), miden **1520x920** y pesan **838.9 KB / 839.9 KB**. Los WebP publicados miden también 1520x920 y pesan 54,164 / 54,508 bytes.
- La fila del log sigue diciendo 1.25.1, 1520x900, 2026-11-27 y 144.1 KB. Ninguno de los cuatro datos coincide ya con el archivo.
- El par del recortador está descuadrado: EN 1078x905 (113.8 KB WebP) frente a ES 1678x1138 (169.4 KB WebP). El log lo registra, pero como si fuera normal; una pareja EN/ES debe compartir encuadre y tamaño.
- La captura `settings-en.png` muestra en su pie "CyberSnap 1.25.1", así que la versión está incrustada en la imagen y ya no corresponde a la release actual. El log acierta al anotar la build 1.25.1, pero el material publicado quedó antiguo.

**Propuesta:** actualizar las filas de CyberSnap con build, fecha, dimensiones y bytes reales; regenerar `video-trimmer-es` con el mismo tamaño que `video-trimmer-en`; decidir si el pie de versión se queda en las capturas (si se queda, hay que regenerarlas en cada release; si no, conviene recortarlo o cubrirlo).

**Texto de log EN propuesto (fila principal):** "| CyberSnap | Main (Overlay) | EN | 1.28.0 | dark | 100% (1520x920) | 2026-12-07 | `public/screenshots/cybersnap/main-en.webp` | 52.9 KB | ... |"
**Texto de log ES propuesto:** misma fila con "Principal (Overlay)" y el peso del WebP ES (53.2 KB).

**Riesgo:** el log es la prueba de que cada captura corresponde a una build verificable. Si no cuadra, la galería deja de ser evidencia.

---

### P-10. Ruta de ajustes incorrecta en wiki y FAQ

**Prioridad:** Media
**Archivo:línea:** `System-Tray.md:42`, `System-Tray.md:96`, `System-Tray-es.md:42`, `System-Tray-es.md:96`, `FAQ.md:157`, `FAQ-es.md:157`

**Cita EN:** "**Settings → General → Startup → Keep CyberSnap visible in the tray**" y "1. Go to Settings → General → Startup".
**Cita ES:** "**Configuración → General → Inicio → Mantén CyberSnap visible en la bandeja**".

**Evidencia:**
- `src/CyberSnap/UI/SettingsWindow.xaml:3395` define la etiqueta de sección visible como `Text="System"`.
- `Settings.md:45` documenta esa misma sección como "### System", y `Installation-and-Setup.md` usa "Settings → General → System → Launch on startup".
- No existe una sección "Startup" ni "Inicio" en la ventana; el grupo es General y la sección System.

**Propuesta EN:** "**Settings → General → System → Keep CyberSnap visible in the tray**" y "1. Go to Settings → General → System".
**Propuesta ES:** "**Configuración → General → Sistema → Mantén CyberSnap visible en la bandeja**" y "1. Ve a Configuración → General → Sistema".

**Riesgo:** el lector busca una sección que no está en la ventana. Además, la etiqueta `System` del XAML no tiene `SourceText`, así que conviene confirmar por separado que se traduce en la interfaz española.

---

### P-11. El caption principal menciona un trazo libre que no aparece

**Prioridad:** Baja
**Archivo:línea:** `README.md:86`, `README.es.md:86`, `_Website/src/data/apps/cybersnap.json:103`

**Cita EN:** "On-screen region selection and annotation overlay with arrows, freehand strokes, shapes, ruler measurements and quick confirmation controls."
**Cita ES:** "Superposición de selección y anotaciones en pantalla con flechas, trazo libre, formas, regla en píxeles y controles de confirmación."

**Evidencia:** la imagen `main-en.png` / `main-es.png` muestra dos flechas, un recuadro, un texto "CyberSnap", una medida de regla y la barra de confirmación. No hay trazo libre ni varias formas. La captura del editor sí muestra formas, pero es otra imagen.

**Propuesta EN:** "On-screen region selection and annotation overlay with arrows, a rectangle, ruler measurements and quick confirmation controls."
**Propuesta ES:** "Superposición de selección y anotaciones en pantalla con flechas, un recuadro, medidas de regla y controles de confirmación."

**Riesgo:** bajo, pero es una afirmación sobre el contenido de una imagen que el lector puede desmentir a simple vista.

---

### P-12. Cuatro nombres para la misma ventana de ajustes

**Prioridad:** Baja
**Archivo:línea:** `README.md:159` frente a `README.md:236` y `:324`; `_Website` no aplica; `Languages-and-Localization-es.md:13`

**Citas:**
- `README.md:159`: "...under Configuration → Tools → Zoom".
- `README.md:324`: "...in **Settings → Hotkeys**".
- `Languages-and-Localization-es.md:13`: "1. Abre **Ajustes** en CyberSnap."
- El resto de la wiki en español usa "Configuración".

**Evidencia:** la captura `settings-en.png` muestra el título de ventana "Configuration" y la barra lateral con "General", "Capture", "Video & GIF", "Tools"... El catálogo traduce `Settings` como "Settings" en EN y "Ajustes" en ES, mientras el título de ventana se traduce como "CyberSnap · Configuration" / "CyberSnap · Configuración". La documentación mezcla los dos nombres y el español añade un tercero.

**Propuesta:** elegir un nombre para la ventana en cada idioma y usarlo siempre. Recomiendo "Settings" en inglés y "Configuración" en español, y reservar "Configuration" solo para el título de ventana. Cambiar `Languages-and-Localization-es.md:13` a "Abre **Configuración** en CyberSnap."

**Texto EN de referencia:** "Settings → General → System", "Settings → Tools → Zoom", "Settings → Hotkeys".
**Texto ES de referencia:** "Configuración → General → Sistema", "Configuración → Herramientas → Zoom", "Configuración → Teclado".

**Riesgo:** navegación confusa, sobre todo para quien sigue la wiki en español y ve "Ajustes" en la barra lateral.

---

### P-13. `Settings.md` titula "Gallery (History Tab)"

**Prioridad:** Baja
**Archivo:línea:** `Settings.md:266`

**Cita:** "## Gallery (History Tab)"
**Evidencia:** la pestaña visible en la captura y en el XAML se llama "Gallery"; `Settings-es.md:266` ya aclara "La pestaña en sí se llama **Galería** en la interfaz."

**Propuesta EN:** "## Gallery" y, si hace falta el matiz, una frase: "The tab is labelled **Gallery** in the interface."
**Propuesta ES:** mantener "## Galería (pestaña Historial)" con la aclaración actual, o simplificar a "## Galería".

**Riesgo:** bajo; solo afecta a la búsqueda mental de la pestaña.

---

### P-14. Encabezados sin traducir en README.es

**Prioridad:** Baja
**Archivo:línea:** `README.es.md:40` y `README.es.md:57`

**Citas:** "## 📑 Table of Contents" y "<summary><strong>🔗 Related links (outside this README)</strong></summary>"

**Evidencia:** el resto del README.es está traducido, incluidos el índice y los enlaces. Son dos restos de la plantilla inglesa.

**Propuesta EN:** sin cambios.
**Propuesta ES:** "## 📑 Índice" y "<summary><strong>🔗 Enlaces relacionados (fuera de este README)</strong></summary>".

**Riesgo:** bajo; rompe la alineación editorial, no la navegación (los anclajes del índice ya son españoles).

---

### P-15. CHANGELOG sin `[Unreleased]` y plantilla con notas de 1.28.0

**Prioridad:** Media (necesita decisión)
**Archivo:línea:** `CHANGELOG.md:5` y `.github/release-template.md:8-40`

**Cita:** `CHANGELOG.md` empieza en "## [1.28.0] - 2026-12-03"; no hay sección `[Unreleased]`.
**Evidencia:** `.github/release-template.md` conserva el resumen y los cuatro highlights de 1.28.0, con un comentario que pide reescribirlos antes de etiquetar. El workflow `release.yml` valida el resumen (`validate-release-summary.mjs`), pero la plantilla sigue siendo el texto de la release anterior.

**Propuesta:** añadir una sección `## [Unreleased]` vacía al principio del CHANGELOG y dejar la plantilla en blanco o con marcadores (`{{summary}}`) en lugar de las notas de 1.28.0.

**Texto propuesto (CHANGELOG):**
```
## [Unreleased]

### 🇺🇸 English

- Pending.

### 🇪🇸 Español

- Pendiente.
```

**Riesgo:** si se etiqueta sin reescribir la plantilla, la release repetirá las notas de 1.28.0. La decisión es de proceso, no de redacción.

---

### P-16. WinGet: pipeline listo, publicación atrasada

**Prioridad:** Informativo. Sin propuesta de corrección, según la instrucción de esta auditoría.

**Evidencia:**
- Los manifiestos `winget-version.yaml`, `winget-locale.yaml` y `winget-installer.yaml` usan marcadores `{{VERSION}}`, `{{TAG}}` e `{{INSTALLER_HASH}}`, y `release.yml` los rellena y valida con `winget validate` antes de adjuntarlos a la release.
- La URL del instalador (`.../download/{{TAG}}/CyberSnap-Setup-{{TAG}}.exe`) coincide con el asset real: `CyberSnap-Setup-v1.28.0.exe`. `Build-Installer.ps1` conserva el prefijo `v` en el nombre del archivo, así que no hay desajuste.
- `submit-winget.yml` corre en `release: published` y en `workflow_dispatch`, exige release estable, prueba la política con `submit-winget.checks.mjs` y actualiza un único PR pendiente con `WINGET_PAT`.
- En `microsoft/winget-pkgs` no hay manifiesto publicado para `CyberGems.CyberSnap` (404 en `manifests/c/CyberGems/CyberSnap`). Hay un PR abierto, el **#449919 "CyberGems.CyberSnap version 1.25.1"**, y PRs cerrados para 1.18.0, 1.19.0, 1.20.1 y 1.21.0. Las versiones 1.26.0, 1.27.0 y 1.28.0 no aparecen.

**Lectura:** el automatismo funciona, pero la cola de revisión de winget-pkgs va por 1.25.1. No toco nada aquí.

---

## Ficha en `_Website`

Todo lo siguiente es solo lectura. No se editó `published`, `suite.json`, `translation-status.json`, assets ni capturas.

### W-01. `license` visible como "GPLv3"

**Prioridad:** Alta
**Archivo:línea:** `src/data/apps/cybersnap.json:10`

**Cita:** `"license": "GPLv3",`

**Evidencia:** el mismo criterio que P-03. `public/suite.json` no incluye el campo de licencia, así que el cambio sería solo en la ficha.

**Propuesta EN/ES (campo único, sin idioma):** `"license": "GPL-3.0-only",`

**Riesgo:** la ficha es la primera superficie pública que ve un usuario; debe coincidir con el manifiesto de WinGet y con la sección License del README.

---

### W-02. `translationStatus` dice "unspecified" pese al aviso de la ficha

**Prioridad:** Media
**Archivo:línea:** `src/data/translation-status.json:26`

**Cita:** `"nativeReview": "unspecified",`

**Evidencia:** la propia ficha afirma en `cybersnap.json:76`: "Wording in German, French, Italian and Portuguese awaits native-speaker review". `"pending"` es un valor ya usado en el mismo archivo (CyberPaste y otras apps), así que no hay que inventar esquema.

**Propuesta:** `"nativeReview": "pending",` y valorar `"visualReview": "pending"` si la revisión visual de las capturas EN/ES sigue abierta.

**Riesgo:** el estado agregado contradice el texto de la ficha y la salvedad que pide `AGENTS.md`.

---

### W-03. Orden de la galería y caption con "freehand"

**Prioridad:** Baja
**Archivo:línea:** `src/data/apps/cybersnap.json:103`, `:109-124`

**Cita:** el caption principal incluye "freehand strokes"; la galería coloca `editor-en.webp` en la posición 2 y `video-record-en.webp` en la 3.

**Evidencia:**
- La captura principal no muestra trazo libre (ver P-11).
- El orden natural del flujo es captura, grabación y después edición. El registro `docs/screenshots-log.md` lista la grabación antes que el editor, y `docs/screenshots.md` describe la segunda entrega como editor más OCR. La ficha usa editor antes que grabación, así que las tres fuentes no cuentan la misma historia.

**Propuesta EN (caption):** "On-screen region selection and annotation overlay with arrows, a rectangle, ruler measurements and quick confirmation controls."
**Propuesta ES:** "Superposición de selección y anotaciones en pantalla con flechas, un recuadro, medidas de regla y controles de confirmación."

**Propuesta de orden:** mover la entrada del editor después de `video-record`, para que la galería siga captura → grabación → edición → OCR → galería → recortador. Es una decisión editorial, no un error de datos.

**Riesgo:** bajo. Afecta a la lectura de la galería, no a la validez de las imágenes.

---

### W-04. Log de capturas compartido con el repo

**Prioridad:** Media
**Archivo:línea:** `docs/screenshots-log.md:19-20`, `:92-93`

Se solapa con P-09. En la ficha se ve además que el log registra los WebP con su peso real en la mayoría de filas (por ejemplo, editor 56.6 KB, QR 18.0 KB), lo que confirma que la fila principal es la única desactualizada y que el método del log es correcto.

**Propuesta:** aplicar la misma corrección de P-09 en el log, sin tocar las imágenes desde esta auditoría.

---

## Lo verificado como correcto

- **Badge de versión:** el README y README.es leen `Version` de `src/CyberSnap/CyberSnap.csproj` (1.28.0) y enlazan a `releases/latest`. No hay versión fija en texto de usuario; las menciones "1.20.1" y "v1.13" son históricas y están permitidas.
- **Release real:** `v1.28.0` con assets `CyberSnap-Setup-v1.28.0.exe`, `CyberSnap-v1.28.0-Portable-win-x64.zip`, los tres manifiestos de WinGet y `SHA256SUMS.txt`. El nombre del instalador coincide con la URL del manifiesto.
- **Idiomas:** `LocalizationService.cs:25-30` registra en, de, es, fr, it y pt-BR. Los seis catálogos tienen 3351 claves y 0 claves faltantes respecto a `en.json`. `es.json` conserva 128 claves heredadas (frases inglesas usadas como clave) que el guard trata como retenidas y avisa, no como error; no hay claves perdidas.
- **Instalador:** `CyberSnap.iss` instala por usuario (`PrivilegesRequired=lowest`, `{localappdata}\Programs\CyberSnap`), registra solo `.csnp`, usa el mismo valor `HKCU\...\Run` que la app e incluye los seis idiomas mediante `InstallerLocalizationFile`. Coincide con README y wiki.
- **FFmpeg:** `scripts/Get-BundledFfmpeg.ps1:13` fija `9.0.2` y `third-party/ffmpeg/README.md` documenta la misma build essentials con libx264. README dice "FFmpeg 9.0.2 essentials" y es correcto.
- **Runtime:** el publish es self-contained (`Publish-CyberSnap.ps1` y la comprobación de `Test-SelfContainedBundle.ps1`), y README explica bien la diferencia con `dotnet build`.
- **Escala de interfaz:** `Settings.md` dice "100% (1.1, default)". `AppSettings.cs:607-608` confirma que el factor real 1.1 se muestra como "100%". No es una errata.
- **Audio y difuminado:** la ficha web afirma micrófono y audio del sistema; `VideoRecorder.cs` usa `WasapiLoopbackCapture` y `AppSettings.RecordMicrophone` existe. El difuminado existe como `BlurRect` en overlay y editor. Ambas afirmaciones son ciertas.
- **Autoguardado:** "files auto-save locally" es correcto: `SaveToFile` es `true` por defecto.
- **Privacidad, actualización:** `PRIVACY.md` describe la comprobación al iniciar con `AutoCheckForUpdates`; el código la lanza 3 segundos después del arranque y el ajuste está activo por defecto. La fila de la tabla es correcta, solo falta el detalle temporal en la FAQ (P-08).
- **CyberSnap Share:** TTL de 48 horas en `config.example.php:18` y servidor por defecto `https://cybersnap.cybergems.org` en el proveedor. Coincide con PRIVACY, FAQ y wiki.
- **Capturas:** existen 22 PNG locales (11 parejas EN/ES) y 22 WebP en la ficha (11 vistas). La nomenclatura y los alt/caption coinciden entre README y ficha salvo lo indicado en P-11.
- **Wiki:** las páginas EN/ES existen por pares, con encabezados alineados; no hay enlaces rotos a `Capture-Widget-es`, `Languages-and-Localization-es`, `Keyboard-Shortcuts-es` ni `FAQ-es`.
- **`docs/maintainers.md` y `third-party/ffmpeg/README.md`:** ambos existen y sostienen los enlaces del README.
- **`AGENTS.md`:** leído, no modificado y no incluido en el commit.

---

## Decisiones pendientes de Carlos

1. **Licencia:** confirmar `GPL-3.0-only` como texto visible en README, FAQ, footer y ficha web, o mantener "GPLv3" y añadir el SPDX solo en la sección License. WinGet ya declara `only`.
2. **Nombre de la ventana de ajustes:** unificar en "Settings / Configuración" o en "Configuration / Configuración". Afecta a README, wiki y capturas.
3. **Versión en capturas:** decidir si el pie "CyberSnap 1.25.1" de `settings-en/es` se queda. Si se queda, hay que regenerar en cada release; si no, hay que rehacer la captura.
4. **Orden de la galería web:** captura → grabación → edición (recomendado) o mantener editor antes de grabación.
5. **CHANGELOG `[Unreleased]`:** añadirlo o dejar que la plantilla de release sea la única fuente.
6. **Palabra "telemetría":** los textos actuales la usan en README, PRIVACY y FAQ. Si se quiere evitar en texto visible, hay que reescribir esas frases ("no se envía ningún dato de uso"), no solo una.

---

## Lo que necesito de ti

- Confirmar las seis decisiones de la sección anterior, en especial la licencia y el nombre de la ventana.
- Autorizar si quieres que la corrección se limite a documentación (README, PRIVACY, FAQ, wiki, ficha web) o si además esperas cambios de código para `TessdataService` y para la etiqueta `System` del XAML.
- Decidir si `_Website` se corrige en un cambio aparte, ya que esta auditoría no escribió nada allí.
- Indicar si el log de capturas se actualiza a mano o con el script de captura de la app.

---

## Propuestas

1. **Corregir primero los cuatro hallazgos altos** (P-01, P-02, P-03 y W-01) en una sola rama de documentación, con EN/ES alineados y sin tocar capturas. Es el bloque que más afecta a confianza pública y no depende de decisiones de diseño.
2. **Regenerar y registrar las capturas de CyberSnap en una segunda pasada** (P-09 y W-03): pareja del recortador al mismo tamaño, filas del log con build y fecha reales, y decisión sobre el pie de versión.

No aplicaré ninguna corrección sin tu autorización.
