# Fuentes tipográficas para prellenado documental

El motor PDF (`PDFsharp 6.2.4` / `OfficialFontResolver`) resuelve las familias `Arial` y `Century Gothic` en este orden de prioridad:

1. **Override institucional (opcional):** si `Documents__FontsRootPath` (`/app/document-fonts` en Docker) contiene `arial.ttf` o `GOTHIC.TTF` (búsqueda *case-insensitive*) con licencia institucional, se utilizan prioritariamente.
2. **Fuentes open-source embebidas (cero configuración manual):**
   - `Arial` → `LiberationSans-Regular.ttf` (instalada vía `font-liberation` en `backend/Dockerfile`) o `bundled/Arimo-Regular.ttf` (SIL OFL 1.1, métricamente compatible con Arial).
   - `Century Gothic` → `bundled/Questrial-Regular.ttf` (SIL OFL 1.1, geométrica sans-serif TrueType `.ttf`).

Para verificar las fuentes y el prellenado en cualquier entorno (sin base de datos):

```bash
docker compose run --rm --no-deps backend --check-fonts
```
