# Privacidad — CyberSnap

CyberSnap funciona en tu PC y **no tiene cuenta, telemetría, SDK de analítica ni anuncios**. Al capturar, editar o guardar una imagen localmente, la app no la sube a ningún servidor.

Los datos locales (capturas, grabaciones, texto OCR y ajustes) se guardan en `%APPDATA%\CyberSnap\` (ajustes, logs y galería), la carpeta que elijas para las capturas y las copias de seguridad. El desinstalador estándar conserva los datos. La rutina interna `--uninstall` elimina `%APPDATA%\CyberSnap`.

## Cuándo CyberSnap se conecta a internet

Estas son todas las conexiones que CyberSnap hace por su cuenta. Ninguna envía tu capturas, grabaciones, texto OCR o ajustes. Como en cualquier petición de internet, el servidor ve tu dirección IP.

| Cuándo | Dónde | Para qué | Cómo desactivarlo |
|---|---|---|---|
| Al iniciar, si está activado | `api.github.com/repos/CyberGems/CyberSnap/releases/latest` | Consultar una versión nueva | `AutoCheckForUpdates` |

La traducción usa MyMemory (`api.mymemory.translated.net`) de forma predeterminada; Google Translate (`translation.googleapis.com`) solo se usa si lo seleccionas y añades tu propia clave de API. Las subidas van al proveedor que elijas (CyberSnap Share, ImgBB, Imgur, S3, FTP/SFTP o un webhook). El OCR usa los idiomas de reconocimiento instalados en Windows; CyberSnap no descarga paquetes de idioma. Si falta uno, instala la característica de idioma correspondiente desde Configuración de Windows.

Si usas **CyberSnap Share**, la app envía la captura que compartes al servidor para generar un enlace. En el servicio oficial de CyberGems, el enlace caduca a las 48 horas. Hasta entonces, cualquiera que tenga el enlace puede ver la imagen. Si eliges otro proveedor de subida, se aplican sus propias reglas de acceso y conservación.

## Qué lee CyberSnap de tu PC

CyberSnap lee el área de pantalla que eliges capturar. La captura se procesa localmente. Todo lo que cambia el sistema pide confirmación antes y, cuando es posible, guarda una copia para poder deshacerlo.

## Dudas

Abre un issue: https://github.com/CyberGems/CyberSnap/issues

Para una pregunta concreta sobre privacidad, usa la [página de contacto](https://cybergems.org/contact). La declaración general de la suite está en [cybergems.org/es/privacy](https://cybergems.org/es/privacy).
