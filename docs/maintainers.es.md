# Guía para mantenedores

[English](maintainers.md) · **Español**

Internos de release y CI para quienes mantienen CyberSnap. Los pasos de compilación siguen en el [README](../README.es.md).

## Verificación local

`pwsh -NoProfile -File scripts/Invoke-CiSteps.ps1` reproduce en local las comprobaciones del workflow `verify-capture-tools`. Ejecuta primero los cuatro guards de localización, después compila una vez el proyecto de smoke y ejecuta cada paso del workflow, guardando un registro por paso y un `summary.txt` con el resultado y la duración.

Para un cambio de traducción o de texto de interfaz bastan los guards, que terminan en torno a un minuto: `pwsh -NoProfile -File scripts/Invoke-CiSteps.ps1 -Only localization,untranslated-text,missing-xaml-text,hardcoded-ui-text`.

Usa `-Background` para la ejecución completa; devuelve el control de inmediato y el archivo de resumen muestra el avance. Los guards se seleccionan por los nombres listados en `scripts/Invoke-CiSteps.ps1` y su fila muestra `checks=n/a`, porque emiten un veredicto y no un recuento de pruebas.

## Verificación del instalador

Ejecuta manualmente [Verify Windows installer](https://github.com/CyberGems/CyberSnap/actions/workflows/verify-installer.yml) para comprobar la instalación, el inicio automático al abrir una sesión real de Windows y la desinstalación en una VM desechable. Las comprobaciones usan cuentas estándar con las solicitudes de credenciales de UAC activadas y conservan el instalador y los registros durante siete días como artefactos de Actions, sin crear una release. El parámetro opcional `installer_run_id` reutiliza un instalador de prueba anterior únicamente si no han cambiado las fuentes del empaquetado. `scripts/Test-Installer.ps1` está pensado exclusivamente para esas VM alojadas y rechaza su ejecución local normal.

## Ciclo de release en WinGet

`CyberGems.CyberSnap` está publicado en la fuente comunitaria de winget. La primera solicitud, PR [#449919](https://github.com/microsoft/winget-pkgs/pull/449919), se abrió el 2026-10-10 para v1.25.1 y se fusionó el 2026-12-10.

La demora se debió a la cola de moderadores voluntarios, no a un fallo de validación: el CLA se firmó el mismo día de apertura, la validación pasó y se publicaron ocho recordatorios automáticos antes de que un moderador verificara y aprobara la solicitud.

El fork puede quedar por detrás del repositorio original. GitHub sirve el commit nuevo del original a través del fork, pero un árbol que solo existe en el original no es un `base_tree` válido para escribir en el fork, y la API responde HTTP 422 `base_tree is not a valid tree oid`. El script adelanta `master` del fork hasta el original antes de crear la rama de la solicitud; esto es `syncForkMaster` en `.github/scripts/submit-winget.mjs`, añadido en el PR [#12](https://github.com/CyberGems/CyberSnap/pull/12). Mantén ese paso al copiar el kit a otra app.

Cuando una solicitud tiene la etiqueta `Validation-Completed`, está en la cola de moderación. Un commit nuevo elimina esa etiqueta y reinicia la revisión, así que el workflow congela a propósito la solicitud en cola. Los releases v1.26.0, v1.27.0 y v1.28.0 ejecutaron el workflow correctamente, pero se saltaron actualizar esa solicitud. Por eso el catálogo puede ir varios releases por detrás de GitHub.

Tras una fusión:

- Confirma la versión y el hash publicados con `winget show --id CyberGems.CyberSnap --exact --source winget`.
- Comprueba que el campo `License` del manifiesto publicado coincide con el identificador SPDX del repositorio. El manifiesto 1.25.1 usaba `GPL-3.0-or-later`; el de 1.28.1 usa `GPL-3.0-only`, igual que el repositorio.
- El siguiente release estable crea una solicitud nueva para su versión. Una vez fusionada la actual, no queda ninguna solicitud pendiente que actualizar.

Los tiempos de revisión en la fuente comunitaria son imprevisibles. No prometas un plazo fijo para los PR de versión. El PR [#503235](https://github.com/microsoft/winget-pkgs/pull/503235) fue la primera solicitud de solo versión que se fusionó por sí sola en este repositorio: se abrió el 2026-12-11 a las 04:31 UTC, pasó sus diez comprobaciones y se fusionó a las 05:45 UTC, 74 minutos después. Toma ese dato como una sola medición, no como una regla.

## Sincronización de los iconos del About

Antes de compilar cada release, CI actualiza los iconos del About desde los repositorios oficiales indicados en `scripts/SuiteIconSources.json`. Comprueba que todas las apps del catálogo tengan una fuente, que los PNG se decodifiquen y que cumplan los límites de tamaño y dimensiones cuadradas. Valida el conjunto completo antes de reemplazar imágenes; una fuente ausente o inválida detiene el release. El resumen del proceso muestra las URL y los hashes SHA256. El [workflow de verificación de iconos](https://github.com/CyberGems/CyberSnap/actions/workflows/verify-suite-icons.yml) comprueba el proceso sin publicar un release.

Al preparar un release localmente, ejecuta `pwsh -NoProfile -File scripts/Sync-SuiteIcons.ps1` antes de compilar y crear la etiqueta. Revisa los PNG modificados e inclúyelos en el commit de preparación del release. Añade `-Check` para detectar copias desactualizadas sin modificar archivos. Para trabajar sin conexión, `-Source Local` lee los originales de los repositorios vecinos (o de `-ProjectsRoot <carpeta>`).

La acción reutilizable para Windows de `.github/actions/sync-suite-icons` admite las otras apps mediante una configuración JSON relativa a su repositorio (entrada `config`). `destinations` indica las carpetas de iconos y `catalogs` enumera archivos y expresiones regulares cuyo primer grupo captura el identificador de la app. Los marcadores opcionales `start` / `end` limitan la búsqueda a la lista del About; `exclude` refleja los elementos que la interfaz filtra, como la propia app en un catálogo compartido. El registro compartido debe cubrir todas las apps mostradas. Cada proyecto fija la acción a un commit revisado; todas las imágenes se validan antes de modificar los destinos.
