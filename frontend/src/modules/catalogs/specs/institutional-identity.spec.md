# Especificación Frontend: Autoridades y Logotipos Institucionales

## Propósito

Vista administrativa compacta a pantalla completa (`/catalogs/institutional-identity`) para gestionar la rotación auditada de titulares firmantes (`institutional_authorities`) y la biblioteca inmutable de revisiones PNG de logotipos (`document_logos`) empleadas por el motor de plantillas PDF.

## Requerimientos de UI y Accesibilidad

1. **Layout `100dvh` Sin Scroll Exterior (`fullscreen-page`):**
   - Contenedor `UiBasePage` (`:fluid="true"`, `fullscreen-page`) con encabezado ejecutivo `.exec-header` y 4 KPIs compactos (`Cargos Oficiales`, `Titulares Activos`, `Historial Cargo`, `Revisiones PNG`).
   - Cuadrícula simétrica de 2 columnas de altura fija (`flex: 1; min-height: 0; overflow: hidden`) con desplazamiento exclusivamente interno en las tablas/listas inferiores.

2. **Columna Izquierda — Autoridades Institucionales:**
   - Selector accesible `Cargo institucional` sincronizado con pestañas rápidas para los 4 cargos (`Dirección`, `Jefatura de Vinculación`, `Oficina de Servicio Social`, `Coordinación de Prácticas`).
   - Recuadro compacto de **Titular Vigente** y recuadro estructurado de **Reemplazo de Titular** (`Título académico`, `Nombre del nuevo titular`, `Cargo para el PDF`, botón `Activar titular`) protegido con `X-CSRF-TOKEN`.
   - Tabla compacta con scroll interno de titulares anteriores del cargo seleccionado.

3. **Columna Derecha — Biblioteca de Logotipos:**
   - Recuadro compacto de carga (`Nombre del logotipo`, `Archivo PNG`, botón `Cargar revisión`) protegido con `X-CSRF-TOKEN`.
   - Lista/tabla con scroll interno y miniatura PNG en vivo de cada revisión registrada (`nombre`, `revisión #`, dimensiones en píxeles).
