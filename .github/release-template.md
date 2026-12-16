<p align="center">
  <img src="https://raw.githubusercontent.com/CyberGems/CyberSnap/main/services/cybersnap-share/public/logo.png" width="120" alt="CyberSnap">
</p>

## 📸 CyberSnap {{VERSION}}: Release Notes

### 🚀 What's new in this release

<!-- IMPORTANT FOR AGENTS & MAINTAINERS: Always rewrite this entire section and highlights with the ACTUAL release notes for this specific new version before tagging. NEVER leave or copy previous version notes! Use 25-45 words for the summary, lead with user-facing changes, and do not repeat the app name or version. Keep the Spanish mirror inside the details block in sync: translate the summary and rewrite the highlights. -->
<!-- COVERAGE: list every commit since the previous tag before drafting. Give every user-facing change at least one highlight and group related commits into one. Skip internal refactors, CI, tests and dependency bumps with no visible effect; keep small visible fixes such as copy, tooltips, shortcuts, themes, icons, spacing, stability and perceptible performance. Review the draft if 15+ user-facing commits produce fewer than 6 highlights, or 40+ total commits fewer than 8. Patch releases may have 1-3 highlights or a plain maintenance-only note. -->
<!-- changelog-summary:start -->
A patch release that fixes uploads and the preview background. Settings stop storing two upload options that no control could change, FTP now looks for a free name instead of overwriting the same file, and a chosen preview color stays after you accept it.
<!-- changelog-summary:end -->

> **New to CyberSnap?** An all-in-one Windows capture suite with area, window and scrolling captures, MP4 and GIF recording, an editor, OCR and QR reading, and a searchable gallery.

---

### ✨ Key Features & Highlights

- **Settings keep only what you can change.** Two upload options that no control could change are gone. Existing profiles keep working, and uploads always overwrite unless “Unique name if file exists” is on.
- **FTP no longer overwrites the same file.** With “Unique name if file exists” on, FTP now looks for a free name instead of writing `name-1` again and again.
- **Your preview background stays.** After you pick a color and accept it, the checkerboard no longer comes back. Another settings instance saved at the same time and replaced your choice.

<details>
<summary><b>🇪🇸 Ver notas de la versión en Español</b></summary>

### 🚀 Novedades de esta versión

Una versión de parche que corrige las subidas y el fondo de vista previa. Configuración deja de guardar dos ajustes de subida que ningún control podía cambiar, FTP busca un nombre libre en vez de sobrescribir el mismo archivo, y el color de vista previa elegido se mantiene al aceptarlo.

> **¿Nuevo en CyberSnap?** Una suite de captura todo en uno para Windows: capturas de área, ventana y página desplazable, grabación en MP4 y GIF, editor, OCR y lectura de códigos QR, y una galería con búsqueda por contenido.

---

### ✨ Novedades destacadas

- **Configuración guarda solo lo que puedes cambiar.** Ya no existen dos ajustes de subida que ningún control podía cambiar. Los perfiles existentes siguen funcionando y las subidas siempre sobrescriben salvo que «Nombre único si el archivo existe» esté activo.
- **FTP ya no sobrescribe el mismo archivo.** Con «Nombre único si el archivo existe» activo, FTP busca un nombre libre en vez de escribir `nombre-1` una y otra vez.
- **Tu fondo de vista previa se mantiene.** Después de elegir un color y aceptarlo, el damero ya no vuelve. Otra instancia de ajustes guardaba a la vez y reemplazaba tu elección.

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
