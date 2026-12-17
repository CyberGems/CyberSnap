# Capturas de referencia de los temas

Estos PNG son capturas `RenderTargetBitmap` de ventanas reales de CyberSnap, guardadas por el guard de contraste de la suite de smoke. Sirven como referencia para revisar los temas visualmente; no son imágenes patrón que los tests comparen.

Los dos archivos versionados muestran el toast de logro y el aviso de actualización en tema claro, las superficies donde las tintas fijas y brillantes antes eran ilegibles.

Para regenerarlas (o capturar otras ventanas y temas) en cualquier carpeta:

```
dotnet run --project tests/CyberSnap.ResultTabs.Smoke -- --theme-contrast-only <carpeta>
```

El guard escribe un PNG por ventana y tema, por ejemplo `toast-achievement-Light.png` o `update-notice-Grayscale.png`, y falla si algún texto queda por debajo de 4.5:1 de contraste.
