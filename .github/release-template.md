<p align="center">
  <img src="https://raw.githubusercontent.com/CyberGems/CyberSnap/main/services/cybersnap-share/public/logo.png" width="120" alt="CyberSnap">
</p>

## 📸 CyberSnap {{VERSION}}: Release Notes

### 🚀 What's new in this release

<!-- IMPORTANT FOR AGENTS & MAINTAINERS: Always rewrite this entire section and highlights with the ACTUAL release notes for this specific new version before tagging. NEVER leave or copy previous version notes! Use 25-45 words for the summary, lead with user-facing changes, and do not repeat the app name or version. Keep the Spanish mirror inside the details block in sync: translate the summary and rewrite the highlights. -->
<!-- COVERAGE: list every commit since the previous tag before drafting. Give every user-facing change at least one highlight and group related commits into one. Skip internal refactors, CI, tests and dependency bumps with no visible effect; keep small visible fixes such as copy, tooltips, shortcuts, themes, icons, spacing, stability and perceptible performance. Review the draft if 15+ user-facing commits produce fewer than 6 highlights, or 40+ total commits fewer than 8. Patch releases may have 1-3 highlights or a plain maintenance-only note. -->
<!-- LENGTH: GitHub cuts release bodies around 10,000 characters on the releases list page and can split a link or table there, so keep this rendered body under 9,700 characters. `node .github/scripts/validate-release-summary.mjs` enforces it. -->
<!-- changelog-summary:start -->
Accent tints reach every surface. Ctrl+/ opens searchable shortcuts. Quick setup guides first use. The editor adds layer ordering, text wrapping and canvas fixes. Trimmer exports audio, Gallery stays sharp at any DPI, and security and FFmpeg fixes protect updates and recording.
<!-- changelog-summary:end -->

> **New to CyberSnap?** An all-in-one Windows capture suite with area, window and scrolling captures, MP4 and GIF recording, an editor, OCR and QR reading, and a searchable gallery.

---

### ✨ Key Features & Highlights

**New features**

- ⌨️ **Searchable keyboard shortcuts.** Ctrl+/ opens a standalone shortcuts window with search, grouped sections and theme support from Help and More.
- ✨ **Quick setup.** The first-run assistant is now a three-step Quick setup for language, appearance, main shortcut and after-capture behavior.
- ✏️ **A stronger editor.** Undoable layer order actions with configurable shortcuts, text wrap width for long words and CJK, inline text fixes, undoable guides, atomic project saves, and canvas fixes that keep the view and bounds.
- 🎬 **Trimmer audio export.** Save the selected range as WAV or MP3, use new More menu actions and toggles, and see a precise-cut size estimate from stream bitrates.

**Improvements**

- 🎨 **Accent tints everywhere.** Theme and tint pickers are unified with live previews, and the accent reaches the editor, toasts, widget, preview, result windows, banners, Gallery, recording bar and title bars. Adaptive branding follows the theme and tint too.
- 🖼️ **Gallery polish.** Vector icons at any DPI, click-to-copy with a Copied badge, non-destructive Gallery-only deletes, keyboard access and faster search across tabs.
- 🧭 **A consistent Help menu.** Tray and in-app Help share the same entries and icons, including diagnostic info, shortcuts, updates and About.
- 🪟 **Cleaner windows.** Custom modal dialogs dim the app behind them, native-owned dialogs no longer flash white, and Windows startup follows the real OS registration.

**Fixes**

- 🧹 **Smaller fixes.** Keyboard access for the toast position picker, shortcuts list, tray close button and Gallery controls, normal-case Settings labels, the editor magnifier icon and scrollable tool grid, the color picker Copied badge, and the tray pin tip behavior.

**Security**

- 🔒 **Safer updates and media calls.** Updates require a valid SHA-256 digest, DPAPI no longer falls back to plain text, FFmpeg arguments are passed safely, and missing FFmpeg is detected before MP4 recording starts.

<details>
<summary><b>🇪🇸 Ver notas de la versión en Español</b></summary>

### 🚀 Novedades de esta versión

Hay tintes en toda la interfaz, atajos con búsqueda (Ctrl+/) y configuración rápida inicial. El editor permite ordenar capas, ajusta el texto y corrige el lienzo. El recortador exporta audio. Galería conserva la nitidez a cualquier escala. Mejoran la seguridad de las actualizaciones y la grabación con FFmpeg.

> **¿Nuevo en CyberSnap?** Una suite de captura todo en uno para Windows: capturas de área, ventana y página desplazable, grabación en MP4 y GIF, editor, OCR y lectura de códigos QR, y una galería con búsqueda por contenido.

---

### ✨ Novedades destacadas

**Funciones nuevas**

- ⌨️ **Atajos de teclado con búsqueda.** Ctrl+/ abre una ventana independiente de atajos con búsqueda, secciones agrupadas y temas desde Ayuda y Más.
- ✨ **Configuración rápida.** El asistente inicial es ahora una Configuración rápida de tres pasos para idioma, apariencia, atajo principal y comportamiento tras capturar.
- ✏️ **Un editor más sólido.** Acciones de orden de capas deshacibles con atajos configurables, ancho de ajuste para palabras largas y CJK, arreglos de texto en línea, guías deshacibles, guardado atómico de proyectos y arreglos de lienzo que conservan la vista y los límites.
- 🎬 **Exportar audio del recortador.** Guarda el rango seleccionado como WAV o MP3, usa las nuevas acciones e interruptores del menú Más y ve una estimación de tamaño del corte preciso según las tasas de bits.

**Mejoras**

- 🎨 **Tintes de acento en todas partes.** Los selectores de tema y tinte se unifican con vistas previas en vivo, y el acento llega al editor, avisos, widget, vista previa, ventanas de resultado, banners, Galería, barra de grabación y barras de título. La marca adaptativa sigue también el tema y el tinte.
- 🖼️ **Galería pulida.** Iconos vectoriales en cualquier DPI, clic para copiar con insignia Copiado, borrados de Galería no destructivos, acceso por teclado y búsqueda más rápida entre pestañas.
- 🧭 **Un menú Ayuda coherente.** Ayuda en la bandeja y en la app comparten las mismas entradas e iconos, con info de diagnóstico, atajos, actualizaciones y Acerca de.
- 🪟 **Ventanas más limpias.** Los diálogos modales propios oscurecen la app detrás, los diálogos nativos ya no destellan en blanco y el inicio con Windows sigue el registro real del sistema.

**Correcciones**

- 🧹 **Arreglos pequeños.** Acceso por teclado para el selector de posición de avisos, la lista de atajos, el botón de cerrar de la bandeja y los controles de Galería, etiquetas de Configuración sin mayúsculas forzadas, el icono de lupa y la cuadrícula desplazable del editor, la insignia Copiado del selector de color y el comportamiento del tip de anclar a la bandeja.

**Seguridad**

- 🔒 **Actualizaciones y llamadas multimedia más seguras.** Las actualizaciones exigen un resumen SHA-256 válido, DPAPI ya no vuelve a texto plano, los argumentos de FFmpeg se pasan de forma segura y la falta de FFmpeg se detecta antes de iniciar la grabación MP4.

### ℹ️ Antes de instalar

- **Windows:** esta versión aún no está firmada digitalmente. SmartScreen puede avisar antes de ejecutarla: **Más información › Ejecutar de todas formas**. Cuando Smart App Control está activado, Windows rechaza programas sin firmar; consulta la [política de firma de código](https://github.com/CyberGems/.github/blob/main/CODE_SIGNING.md). Verifica la descarga con los checksums SHA256 que aparecen más abajo.

</details>

---

### ℹ️ Before you install

- **Windows:** this release is not code-signed yet. SmartScreen may ask before it runs: **More info › Run anyway**. Where Smart App Control is on, Windows refuses unsigned programs; see the [code signing policy](https://github.com/CyberGems/.github/blob/main/CODE_SIGNING.md). Verify the download with the SHA256 checksums below.

---

### 📦 Downloads & Packages

> ⬇️ **Direct download:** click a file name to download it now. Same files as in **Assets** at the bottom of this page.

| File | Description | Platform |
| :--- | :--- | :--- |
| **[`CyberSnap-Setup-{{VERSION}}.exe`](https://github.com/CyberGems/CyberSnap/releases/download/{{VERSION}}/CyberSnap-Setup-{{VERSION}}.exe)** | 🚀 **Recommended Installer** (Inno Setup with Start Menu, Desktop & Startup options) | Windows 10 / 11 (x64) |
| **[`CyberSnap-{{VERSION}}-Portable-win-x64.zip`](https://github.com/CyberGems/CyberSnap/releases/download/{{VERSION}}/CyberSnap-{{VERSION}}-Portable-win-x64.zip)** | 💼 **Portable Archive** (Extract and run without installation) | Windows 10 / 11 (x64) |

> 🇺🇸 **WinGet:** once this version appears in the community source, install or upgrade with `winget install --id CyberGems.CyberSnap --exact`. The feed can lag behind this release.
> 🇪🇸 **WinGet:** cuando esta versión aparezca en la fuente comunitaria, instala o actualiza con `winget install --id CyberGems.CyberSnap --exact`. El catálogo puede ir por detrás de esta release.

---

### 🔐 VirusTotal and SHA256

> 🇺🇸 🛡️ The report opens on VirusTotal and does not download anything. Sometimes one or two antivirus providers flag a safe file while the rest clear it; that is usually a false alarm. Our software is threat-free and the [source code is public](https://github.com/CyberGems/CyberSnap), so anyone can check it. Compare the SHA-256 below with your download and use only the links on this page.
> 🇪🇸 🛡️ El informe se abre en VirusTotal y no descarga nada. A veces uno o dos proveedores de antivirus marcan un archivo seguro como amenaza, mientras los demás lo dan por limpio; suele ser una falsa alarma. Nuestro software está libre de amenazas y el [código es público](https://github.com/CyberGems/CyberSnap), cualquiera puede comprobarlo. Compara el SHA-256 de abajo con tu descarga y usa solo los enlaces de esta página.

**Installer**: [View VirusTotal report](https://www.virustotal.com/gui/file/{{INSTALLER_HASH}})

```text
{{INSTALLER_HASH}}
```

**Portable**: [View VirusTotal report](https://www.virustotal.com/gui/file/{{PORTABLE_HASH}})

```text
{{PORTABLE_HASH}}
```

The checksums are also available as a downloadable [SHA256SUMS.txt](https://github.com/CyberGems/CyberSnap/releases/download/{{VERSION}}/SHA256SUMS.txt).

---

📜 **Full changelog:** browse every version in [CHANGELOG.md](https://github.com/CyberGems/CyberSnap/blob/main/CHANGELOG.md).

*Crafted with precision by [CyberGems](https://cybergems.org) · 🇺🇸 Support the project: [Donate](https://cybergems.org/donate) · 🇪🇸 Apoya el proyecto: [Donar](https://cybergems.org/donate)*
