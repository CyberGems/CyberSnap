<p align="center">
  <img src="https://raw.githubusercontent.com/CyberGems/CyberSnap/main/services/cybersnap-share/public/logo.png" width="120" alt="CyberSnap">
</p>

## 📸 CyberSnap {{VERSION}}: Release Notes

### 🚀 What's new in this release

<!-- IMPORTANT FOR AGENTS & MAINTAINERS: Always rewrite this entire section and highlights with the ACTUAL release notes for this specific new version before tagging. NEVER leave or copy previous version notes! Use 25-45 words for the summary, lead with user-facing changes, and do not repeat the app name or version. Keep the Spanish mirror inside the details block in sync: translate the summary and rewrite the highlights. -->
<!-- COVERAGE: list every commit since the previous tag before drafting. Give every user-facing change at least one highlight and group related commits into one. Skip internal refactors, CI, tests and dependency bumps with no visible effect; keep small visible fixes such as copy, tooltips, shortcuts, themes, icons, spacing, stability and perceptible performance. Review the draft if 15+ user-facing commits produce fewer than 6 highlights, or 40+ total commits fewer than 8. Patch releases may have 1-3 highlights or a plain maintenance-only note. -->
<!-- changelog-summary:start -->
Updates now arrive in a floating notice with settings for automatic checks, About reports an up-to-date status, F1 opens it from shared title bars, editor shortcuts are configurable, and tooltips use themed keycaps.
<!-- changelog-summary:end -->

> **New to CyberSnap?** An all-in-one Windows capture suite with area, window and scrolling captures, MP4 and GIF recording, an editor, OCR and QR reading, and a searchable gallery.

---

### ✨ Key Features & Highlights

- **Floating update notices.** Update checks now deliver a standalone notice instead of an in-app banner. Settings control automatic notices, and manual checks report the real result.
- **Clear status in About.** A successful check shows a bold up-to-date status with the current version. A hybrid GitHub Star action in About and the Help menus uses the GitHub CLI when available and opens the repository otherwise.
- **About on function keys.** F1 opens About from every shared title bar, while the editor uses Ctrl+F1 so F1 stays on its Pick tool. Alt+M opens the More menu.
- **Editor shortcuts you can change.** Rotate and flip have single-modifier defaults and can be rebound in Settings. Sharing from the editor uses Ctrl+U, and Settings rejects chords that the window consumes first.
- **Hand cursors that scale.** Panning and dragging use DPI-aware open and closed hand cursors in the editor, preview, trimmer, pin window, widget, recording bar and overlays.
- **Honest window gestures.** Title bar buttons advertise the shortcuts they actually handle: Alt+Up, Alt+Down, Win+Down and Alt+F4. The minimize chip hides while maximized.
- **Safer system close.** Alt+F4 quits the app only when Windows sends a real system close, so closing a preview or widget with Alt held no longer exits CyberSnap.
- **Tooltips that read cleanly.** Shortcut hints render as themed keycaps, long labels wrap instead of stretching one line, and hints stay correct when a translation drops the shortcut text.
- **Settings and chrome polish.** Settings gains the suite-standard saved pulse and close button with balanced footer spacing. Dark theme title bars and floating chrome use brighter hover ink, with danger hovers unchanged. App-first titles and a rebalanced Share page complete the pass.
- **Tray tooltips that fit.** Long tray tooltips truncate with an ellipsis at 63 characters.
- **Transparent documentation.** Bilingual AI-use and privacy disclosures are linked from both READMEs, and bilingual screenshots cover recording mode, OCR and the main windows.
- **Verifiable downloads.** Every release publishes SHA256SUMS.txt, and the notes explain why an antivirus provider may occasionally flag a safe file.

<details>
<summary><b>🇪🇸 Ver notas de la versión en Español</b></summary>

### 🚀 Novedades de esta versión

Las actualizaciones llegan ahora en un aviso flotante con ajustes para las comprobaciones automáticas, Acerca de indica cuándo todo está al día, F1 lo abre desde las barras de título compartidas, los atajos del editor son configurables y los tooltips usan teclas gráficas con el tema de la app.

> **¿Nuevo en CyberSnap?** Una suite de captura todo en uno para Windows: capturas de área, ventana y página desplazable, grabación en MP4 y GIF, editor, OCR y lectura de códigos QR, y una galería con búsqueda por contenido.

---

### ✨ Novedades destacadas

- **Avisos de actualización flotantes.** Las comprobaciones muestran ahora un aviso independiente en lugar de una notificación dentro de la app. Configuración controla los avisos automáticos y las comprobaciones manuales muestran el resultado real.
- **Estado claro en Acerca de.** Tras una comprobación correcta aparece un estado «al día» en negrita con la versión actual. La acción híbrida para dar estrella en GitHub en Acerca de y los menús Ayuda usa la CLI de GitHub si está disponible y abre el repositorio en caso contrario.
- **Acerca de en teclas de función.** F1 abre Acerca de desde todas las barras de título compartidas, mientras que el editor usa Ctrl+F1 para que F1 siga en su herramienta Pick. Alt+M abre el menú Más.
- **Atajos del editor configurables.** Rotar y voltear tienen valores predeterminados de un solo modificador y se pueden cambiar en Configuración. Compartir desde el editor usa Ctrl+U y Configuración rechaza combinaciones que la ventana consume primero.
- **Cursores de mano que escalan.** Al desplazar o arrastrar se usan cursores de mano abierta y cerrada adaptados al DPI en el editor, la vista previa, el recortador, la ventana fijada, el widget, la barra de grabación y las superposiciones.
- **Gestos de ventana coherentes.** Los botones de la barra de título anuncian los atajos que realmente manejan: Alt+Arriba, Alt+Abajo, Win+Abajo y Alt+F4. La pista de minimizar se oculta con la ventana maximizada.
- **Cierre del sistema más seguro.** Alt+F4 cierra la app solo cuando Windows envía un cierre real del sistema, así que cerrar una vista previa o el widget con Alt pulsado ya no sale de CyberSnap.
- **Tooltips fáciles de leer.** Las pistas de atajos se dibujan como teclas gráficas con el tema, las etiquetas largas se ajustan a varias líneas y las pistas siguen siendo correctas cuando una traducción omite el texto del atajo.
- **Configuración y chrome mejorados.** Configuración incorpora el pulso de guardado y el botón de cierre estándar de la suite con el pie mejor equilibrado. Las barras de título del tema oscuro y los elementos flotantes usan un hover más claro, sin cambiar los hovers de peligro. Los títulos empiezan por el nombre de la app y la página Compartir está mejor equilibrada.
- **Tooltips de la bandeja que caben.** Los tooltips largos de la bandeja se truncan con puntos suspensivos a 63 caracteres.
- **Documentación transparente.** Ambas declaraciones, sobre IA y privacidad, están enlazadas desde los dos README, y las capturas bilingües cubren el modo de grabación, OCR y las ventanas principales.
- **Descargas verificables.** Cada release publica SHA256SUMS.txt y las notas explican por qué algún antivirus puede marcar ocasionalmente un archivo seguro.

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
