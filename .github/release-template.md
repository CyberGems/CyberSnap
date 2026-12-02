<p align="center">
  <img src="https://raw.githubusercontent.com/CyberGems/CyberSnap/main/services/cybersnap-share/public/logo.png" width="120" alt="CyberSnap">
</p>

## 📸 CyberSnap {{VERSION}}: Release Notes

### 🚀 What's new in this release

<!-- IMPORTANT FOR AGENTS & MAINTAINERS: Always rewrite this entire section and highlights with the ACTUAL release notes for this specific new version before tagging. NEVER leave or copy previous version notes! Use 25-45 words for the summary, lead with user-facing changes, and do not repeat the app name or version. Keep the Spanish mirror inside the details block in sync: translate the summary and rewrite the highlights. -->
<!-- COVERAGE: list every commit since the previous tag before drafting. Give every user-facing change at least one highlight and group related commits into one. Skip internal refactors, CI, tests and dependency bumps with no visible effect; keep small visible fixes such as copy, tooltips, shortcuts, themes, icons, spacing, stability and perceptible performance. Review the draft if 15+ user-facing commits produce fewer than 6 highlights, or 40+ total commits fewer than 8. Patch releases may have 1-3 highlights or a plain maintenance-only note. -->
<!-- changelog-summary:start -->
Six complete interface languages bring translated messages, dialogs and accessibility labels throughout the app. Settings search moves into the sidebar, narrow previews keep captures visible, clipboard images carry clearer intent, and the tray tip demonstrates pinning the icon.
<!-- changelog-summary:end -->

> **New to CyberSnap?** An all-in-one Windows capture suite with area, window and scrolling captures, MP4 and GIF recording, an editor, OCR and QR reading, and a searchable gallery.

---

### ✨ Key Features & Highlights

- **Six complete interface languages.** The language selector now offers English, Spanish, German, French, Italian and Brazilian Portuguese, plus Auto. Previously partial languages have been removed so every shipped language has full catalog coverage.
- **Localized messages throughout the app.** Capture and recording errors, achievements, notifications, Gallery dialogs and counts, Settings labels, tooltips and accessibility names now use the translation catalogs.
- **Cleaner German and French text.** Repair garbled characters, use consistent informal German wording and correct the German Quit command. German, French, Italian and Portuguese wording still awaits native-speaker review.
- **Search ready in Settings.** Search now lives in the sidebar and receives focus when Settings opens. Ctrl+F returns to it, and right-click opens the themed editing menu with undo, redo, cut, copy, paste, select all and delete.
- **Visible previews in narrow windows.** The capture viewport stays beside the action panel as the window shrinks, toolbar controls wrap, and Fit contains even very wide or tall captures.
- **A more reliable preview color picker.** The background picker stays open while its own popup takes focus and closes when you switch to another app.
- **Clearer clipboard image intent.** Copied captures identify themselves as images for clipboard managers such as CyberPaste while retaining file-paste support in File Explorer.
- **Installed version in update notices.** The floating update notice shows the version already installed alongside the available update.
- **Animated tray guidance.** The first-run tray tip now demonstrates dragging the icon from the overflow area onto the taskbar.
- **Documentation and community links.** Both READMEs link the website screenshot galleries and include an animated GitHub Star guide.

<details>
<summary><b>🇪🇸 Ver notas de la versión en Español</b></summary>

### 🚀 Novedades de esta versión

Seis idiomas de interfaz completos incorporan mensajes, diálogos y etiquetas de accesibilidad traducidos en toda la app. La búsqueda pasa a la barra lateral, las vistas previas estrechas mantienen visible la captura, el portapapeles identifica mejor las imágenes y una animación enseña a fijar el icono.

> **¿Nuevo en CyberSnap?** Una suite de captura todo en uno para Windows: capturas de área, ventana y página desplazable, grabación en MP4 y GIF, editor, OCR y lectura de códigos QR, y una galería con búsqueda por contenido.

---

### ✨ Novedades destacadas

- **Seis idiomas de interfaz completos.** El selector ofrece inglés, español, alemán, francés, italiano y portugués de Brasil, además de Automático. Se retiran los idiomas parciales para que todos los idiomas incluidos tengan cobertura completa de claves.
- **Mensajes traducidos en toda la app.** Los errores de captura y grabación, logros, avisos, diálogos y contadores de Galería, etiquetas de Configuración, tooltips y nombres de accesibilidad usan ahora los catálogos de traducción.
- **Textos corregidos en alemán y francés.** Se reparan caracteres dañados, se unifica el trato informal en alemán y se corrige su comando Salir. La redacción en alemán, francés, italiano y portugués sigue pendiente de revisión por hablantes nativos.
- **Búsqueda lista en Configuración.** El buscador pasa a la barra lateral y recibe el foco al abrir Configuración. Ctrl+F vuelve a él y el clic derecho abre el menú de edición del tema con deshacer, rehacer, cortar, copiar, pegar, seleccionar todo y eliminar.
- **Vistas previas visibles en ventanas estrechas.** La captura permanece junto al panel de acciones al reducir la ventana, los controles se distribuyen en varias líneas y Ajustar contiene incluso capturas muy anchas o altas.
- **Selector de color de vista previa más fiable.** El selector de fondo permanece abierto cuando su propio desplegable recibe el foco y se cierra al cambiar a otra aplicación.
- **Imágenes identificadas en el portapapeles.** Las capturas copiadas se identifican como imágenes para gestores como CyberPaste y conservan el pegado como archivo en el Explorador.
- **Versión instalada en los avisos de actualización.** El aviso flotante muestra la versión ya instalada junto a la actualización disponible.
- **Guía animada de la bandeja.** El consejo inicial muestra cómo arrastrar el icono desde el área de iconos ocultos hasta la barra de tareas.
- **Documentación y enlaces de comunidad.** Ambos README enlazan las galerías de capturas de la web e incluyen una guía animada para dar estrella en GitHub.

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

*Crafted with precision by [CyberGems](https://cybergems.org)*
