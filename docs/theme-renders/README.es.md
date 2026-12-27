# Capturas de referencia de los temas

Estos PNG son capturas de ventanas reales de CyberSnap, guardadas por la suite de smoke (`RenderTargetBitmap` para las ventanas WPF y `DrawToBitmap` para la pantalla de carga WinForms). Sirven como referencia para revisar los temas visualmente; no son imágenes patrón que los tests comparen.

Los archivos versionados muestran el toast de logro, el aviso de actualización y la pantalla de carga de About en los temas oscuro, gris y claro, para poder comparar las tres caras de un vistazo.

Para regenerarlas (o capturar otras ventanas y temas) en cualquier carpeta:

```
dotnet run --project tests/CyberSnap.ResultTabs.Smoke -- --theme-contrast-only <carpeta>
```

El guard escribe un PNG por ventana y tema, por ejemplo `toast-achievement-Light.png`, `update-notice-Grayscale.png` o `about-splash-Dark.png`, y falla si algún texto queda por debajo de 4.5:1 de contraste.
