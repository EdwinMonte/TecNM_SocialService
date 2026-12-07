# 2.3. Modelado de Procesos de Negocio (BPM — BPMN 2.0)

**Asignatura:** 3.1. Fundamentos de Gestión de Servicios de TI (`IFE-1014`)  
**Estándar de Modelado:** OMG **BPMN 2.0** (*Business Process Model and Notation*, ISO/IEC 19510)  
**Alcance:** Procesos institucionales **reales en producción** del Sistema SI-SSPP (`documentWorkflowVersion=2`)

---

## 1. Archivos Editables BPMN 2.0 y Convenciones

Los diagramas formales se entregan en archivos XML estándar **BPMN 2.0** con definición semántica (`bpmn:collaboration`, `bpmn:process`, `bpmn:laneSet`) y coordenadas gráficas completas (`bpmndi:BPMNDiagram`), 100 % editables en **Camunda Modeler**, **`https://demo.bpmn.io`**, **Bizagi Modeler** o la extensión *BPMN Editor* de VS Code:

| Código | Proceso Modelado | Archivo Editable BPMN 2.0 | Estado del Flujo |
| :---: | :--- | :--- | :---: |
| **BPM-01** | Proceso Institucional de Servicio Social (`480 horas`, Flujo `v2`) | [`bpmn/proceso-servicio-social.bpmn`](./bpmn/proceso-servicio-social.bpmn) | **Real en producción** |
| **BPM-02** | Proceso Institucional de Prácticas Profesionales (`Productividad Laboral`) | [`bpmn/proceso-practicas-profesionales.bpmn`](./bpmn/proceso-practicas-profesionales.bpmn) | **Real en producción** |
| **BPM-03** | Subproceso Transversal de Revisión Documental SGC y Control de PNC | [`bpmn/proceso-revision-documental-pnc.bpmn`](./bpmn/proceso-revision-documental-pnc.bpmn) | **Real en producción** |

> [!IMPORTANT]
> **Fidelidad al sistema real vs. escenarios propuestos:** Todos los diagramas BPMN 2.0 y vistas visuales de las secciones 2, 3 y 4 representan **exclusivamente el comportamiento real vigente** en el código y contratos canónicos ([`social-service.spec.md`](../specs/social-service.spec.md), [`internships.spec.md`](../specs/internships.spec.md) y [`document-workflow-v2.spec.md`](../specs/document-workflow-v2.spec.md)). Las mejoras futuras propuestas se separan e identifican explícitamente en la **Sección 5**.

---

## 2. BPM-01 · Proceso Institucional de Servicio Social (`480 h`)

### 2.1 Participantes, Carriles (*Lanes*) y Responsabilidades

- **Pool Externo — Dependencia / Unidad Receptora** *(Sector Público, Educativo / TecNM interno o Social)*: recibe la Carta de Presentación (`CP`), emite la Carta de Aceptación (`CA`) en hoja membretada y asienta firma/sello autógrafos sobre los reportes bimestrales, evaluaciones y Carta de Terminación (`CT`).
- **Pool Institucional — TecNM Campus Monclova (SI-SSPP):**
  - **Lane 1 · Estudiante (`student`):** inicia apertura conjunta (`Solicitud` + `IMSS`), previsualiza cada PDF antes de enviarlo, descarga anexos prellenados con sus datos y sube evidencias escaneadas firmadas y selladas.
  - **Lane 2 · Sistema SI-SSPP (`.NET 10` + `PostgreSQL 19` + `PDFsharp` + `SignalR`):** ejecuta transacciones atómicas, verifica integridad PDF y hash `SHA-256`, superpone texto vectorial calibrado en puntos sobre plantillas oficiales, asigna folios únicos (`document_series`), notifica en vivo y registra `audit_logs`.
  - **Lane 3 · Vinculación (`social_service_officer` / `department_head`):** verifica visualmente estado `VIGENTE` del IMSS, aprueba la solicitud (`SOL`), dictamina las evidencias del expediente `v2`, gestiona **PNC** si existe desvío normativo, libera el trámite y genera el **Acta Individual** para Servicios Escolares.

### 2.2 Representación Visual Integrada (BPM-01)

```mermaid
flowchart TD
    subgraph DEP["Pool Externo: Dependencia / Unidad Receptora"]
        D_CA["Recibe CP, emite Carta de Aceptación (CA)<br/>y firma/sella R1–R3, Evaluaciones y CT"]
    end

    subgraph EST["Lane: Estudiante (student)"]
        ST(("Inicio:<br/>SSO + ≥70% créd.")) --> T1["Capturar Solicitud (Anexo XVIII)<br/>+ Previsualizar y enviar PDF IMSS"]
        T_FIX_IMSS["Consultar motivo y cargar<br/>nueva Constancia IMSS"] --> T1
        T_INIT["Gestionar CP, recabar CA de dependencia<br/>y subir Carta Compromiso (CC)"]
        T_BIM["Imprimir formatos prellenados, recabar<br/>firma/sello y subir PDFs (R1–R3, 7 EVs, CT)"]
        T_REUP["Subsanar observaciones y<br/>reemplazar archivo PDF"] --> T_BIM
    end

    subgraph SYS["Lane: Sistema SI-SSPP (.NET 10 + PostgreSQL 19 + PDFsharp)"]
        S1["Persistir trámite requested + IMSS<br/>(SHA-256) y notificar vía SignalR"]
        S2["Aprobar apertura del trámite<br/>y habilitar checklist v2 (10 bloques)"]
        S3["Prellenar PDFs vectoriales oficiales<br/>(Anexos XX, XXII, XXIII–XXV y XIX a 480 h)"]
        S4["Liberar SS (folio atómico) y generar<br/>Acta Individual con autoridades activas"]
    end

    subgraph VIN["Lane: Vinculación (social_service_officer / department_head)"]
        V1["Verificar visualmente IMSS VIGENTE<br/>y dictaminar Solicitud (SOL)"]
        GW1{"¿IMSS vigente<br/>y SOL válida?"}
        GW2{"¿Subsanable?"}
        END_CAN(("Fin:<br/>Cancelado"))
        V2["Dictaminar PDF en Bandeja<br/>Unificada SGC"]
        GW3{"Dictamen<br/>SGC"}
        V_PNC["Registrar Producto No Conforme<br/>(PNC ISO 9001) y contención"]
        GW4{"¿100% bloques v2<br/>aprobados?"}
        V3["Descargar Acta Individual y registrar<br/>envío a Servicios Escolares"]
        END_OK(("Fin:<br/>SS Liberado 480 h"))
    end

    T1 --> S1 --> V1 --> GW1
    GW1 -- "No" --> GW2
    GW2 -- "Sí" --> T_FIX_IMSS
    GW2 -- "No" --> END_CAN
    GW1 -- "Sí" --> S2 --> T_INIT
    T_INIT <-. "Entrega CP / Recibe CA" .-> D_CA
    T_INIT --> S3 --> T_BIM
    D_CA -. "Firma y sello autógrafos" .-> T_BIM
    T_BIM --> V2 --> GW3
    GW3 -- "Observado" --> T_REUP
    GW3 -- "Desvío PNC" --> V_PNC --> T_REUP
    GW3 -- "Aprobado" --> GW4
    GW4 -- "Faltan hitos" --> S3
    GW4 -- "100% completo" --> S4 --> V3 --> END_OK
```

### 2.3 Detalle de Elementos BPMN, Reglas Reales y Excepciones (BPM-01)

| Elemento | Identificación Técnica Real en SI-SSPP |
| :--- | :--- |
| **Evento de inicio** | Estudiante autenticado por `TecNM_LoginControl` con perfil activo y elegibilidad `≥ 70 %` de créditos reticulares. |
| **Interacción de apertura** | `POST /api/social-services/submissions` registra en una sola transacción la solicitud (`status = requested`) y la evidencia `IMSS` pendiente tras previsualización obligatoria en navegador. |
| **Compuerta de admisión** | Aprobar la apertura exige `IMSS` revisado visualmente como **VIGENTE** y `SOL` aprobada desde los datos del trámite (sin obligar al alumno a escanear `SOL`). *(Nota de regla real vigente: mientras no se publique plantilla limpia de `CP` SS, `CP` se incorpora y dictamina como PDF firmado cargado en el checklist).* |
| **Prellenado y seguimiento** | `GET /api/social-services/{id}/pdf/{document}` genera con PDFsharp los Anexos `XX`, `XXII` (`R1–R3`), `XXIII` (`EV_SUP1–3`), `XXIV` (`EV_SELF1–3`), `XXV` (`EV_ACT`) y `XIX` (`CT` fijo a `480 h`). |
| **Excepciones y alternativos** | **1)** Texto fuera de caja o dato faltante al generar PDF → `422 documents.text_overflow` / `documents.data_missing` sin truncar texto.<br/>**2)** PDF rechazado → exige motivo de `1–1000` caracteres, conserva archivo histórico y habilita sustitución.<br/>**3)** Incumplimiento al SGC → apertura de **PNC** en `non_conformances`.<br/>**4)** Intento de abrir segundo SS activo → bloqueado por índice único parcial (`422`). |
| **Eventos de fin y valor entregado** | **Fin exitoso:** 480 horas acreditadas, folio de liberación único, **Acta Individual** (`GET .../pdf/individual_act`) lista para Servicios Escolares e impacto reflejado al instante en `SEGUIMIENTO VINCULACIÓN` y **SEP 911.10**. |

---

## 3. BPM-02 · Proceso Institucional de Prácticas Profesionales

### 3.1 Participantes, Carriles (*Lanes*) y Responsabilidades

- **Pool Externo — Empresa Receptora:** recibe la Carta de Presentación foliada (`CP`), remite el **Oficio de Aceptación (`CA`)** en hoja membretada al correo institucional `arturo.martinez@monclova.tecnm.mx`, evalúa y firma el Anexo XVII (`EV`) y expide el Oficio de Terminación (`CT`).
- **Pool Institucional — TecNM Campus Monclova (SI-SSPP):**
  - **Lane 1 · Estudiante (`student`):** solicita `CP` (reemplazo del Microsoft Forms histórico), descarga su `CP` aprobada, captura fechas del Anexo XVII para imprimirlo prellenado y carga `EV` y `CT`.
  - **Lane 2 · Sistema SI-SSPP:** valida elegibilidad (`≥ 80 %`), emite `CP` y `CC` con folios transaccionales únicos, renderiza ambas páginas del Anexo XVII y sincroniza indicadores de colocación empresarial (`Sección XIII` del 911.10).
  - **Lane 3 · Vinculación (`internship_coordinator` / `department_head`):** valida IMSS, autoriza `CP`, **carga y valida exclusivamente el Oficio `CA`** (vinculando empresa, supervisor, convenio y tipo de actividad), dictamina `EV` (con captura calificada de 7 criterios explícitos `0–4`) y `CT`, y emite la Constancia de Liberación (`CC`).

### 3.2 Representación Visual Integrada (BPM-02)

```mermaid
flowchart TD
    subgraph EMP["Pool Externo: Empresa / Organización Receptora"]
        E1["Recibe CP, envía Oficio de Aceptación (CA)<br/>membretado a Vinculación y firma EV + CT"]
    end

    subgraph EST2["Lane: Estudiante (student)"]
        ST2(("Inicio:<br/>SSO + ≥80% créd.")) --> P1["Confirmar datos escolares/turno<br/>+ Previsualizar y enviar PDF IMSS"]
        P_FIX["Subsanar Constancia IMSS"] --> P1
        P_CP["Descargar Carta de Presentación (CP)<br/>y entregar a la Empresa"]
        P_DATES["Guardar fechas de evaluación<br/>para Anexo XVII"]
        P_UP["Recabar firma/sello empresarial<br/>y subir PDFs EV y CT"]
        P_REUP["Corregir documento observado<br/>y recargar PDF"] --> P_UP
    end

    subgraph SYS2["Lane: Sistema SI-SSPP (.NET 10 + PostgreSQL 19 + PDFsharp)"]
        SP1["Validar IMSS y registrar solicitud<br/>requested en transacción atómica"]
        SP2["Emitir Carta de Presentación (CP)<br/>con folio único (Oficio EJ26/PR...)"]
        SP3["Generar PDF prellenado Anexo XVII<br/>(Productividad Laboral · 2 págs.)"]
        SP4["Emitir Constancia de Liberación (CC)<br/>(2 créditos, folio atómico)"]
    end

    subgraph VIN2["Lane: Vinculación (internship_coordinator / department_head)"]
        VP1["Verificar IMSS VIGENTE y<br/>aprobar solicitud de CP"]
        GWP1{"¿Solicitud e<br/>IMSS válidos?"}
        END_PCAN(("Fin:<br/>Cancelado"))
        VP_CA["Incorporar Oficio de Aceptación (CA),<br/>asignar Empresa/Convenio/Actividad y activar"]
        VP_REV["Dictaminar CA, EV (7 criterios)<br/>y CT en Bandeja SGC"]
        GWP2{"¿CA, EV y CT<br/>aprobados?"}
        VP_PNC["Levantar Producto No Conforme<br/>(PNC ISO 9001)"]
        VP_ACT["Registrar envío de acta<br/>a Servicios Escolares"]
        END_POK(("Fin:<br/>PP Liberadas (2 créd.)"))
    end

    P1 --> SP1 --> VP1 --> GWP1
    GWP1 -- "IMSS observado" --> P_FIX
    GWP1 -- "No procede" --> END_PCAN
    GWP1 -- "Sí" --> SP2 --> P_CP
    P_CP -. "Entrega CP" .-> E1
    E1 -. "Envía Oficio CA oficial" .-> VP_CA
    VP_CA --> P_DATES --> SP3 --> P_UP
    E1 -. "Firma EV y CT" .-> P_UP
    P_UP --> VP_REV --> GWP2
    GWP2 -- "Rechazado" --> P_REUP
    GWP2 -- "Desvío PNC" --> VP_PNC --> P_REUP
    GWP2 -- "Aprobados" --> SP4 --> VP_ACT --> END_POK
```

### 3.3 Detalle de Elementos BPMN, Reglas Reales y Excepciones (BPM-02)

| Elemento | Identificación Técnica Real en SI-SSPP |
| :--- | :--- |
| **Evento de inicio** | Estudiante elegible (`≥ 80 %` de créditos) solicita su Carta de Presentación sin requerir aún empresa asignada (`companyId = null` permitido en Paso 1). |
| **Segregación de funciones en `CA`** | Por regla antifraude del contrato `v2`, el estudiante **solo consulta** `CA`; únicamente `internship_coordinator` o `department_head` pueden cargar y aprobar el Oficio de Aceptación recibido de la empresa. |
| **Evaluación Anexo XVII** | `PUT /api/internships/{id}/evaluation-format` guarda fechas para que el estudiante imprima el Anexo XVII limpio en criterios/firmas; la captura digital de los 7 criterios numéricos (`0–4`) es exclusiva de personal autorizado. |
| **Excepciones y alternativos** | Rechazo documental con motivo obligatorio, preservación de archivos sustituidos, bloqueo de eliminación por el alumno sobre `CA` cargada por staff y apertura de **PNC** ante desvíos de proceso. |
| **Valor entregado al usuario** | Eliminación del formulario externo desvinculado, emisión inmediata de `CP` foliada, seguimiento transparente en 5 hitos (`20 %` cada uno: `CP`, `CA`, `EV`, `CT`, `CC`) y acreditación ágil de `2 créditos` complementarios. |

---

## 4. BPM-03 · Subproceso Transversal de Revisión Documental y PNC

Representa el mecanismo interno de aseguramiento de calidad compartido por Servicio Social, Prácticas Profesionales y Vigencia IMSS ([`bpmn/proceso-revision-documental-pnc.bpmn`](./bpmn/proceso-revision-documental-pnc.bpmn)):

```mermaid
flowchart LR
    U1(["Inicio: PDF listo"]) --> U2["Modal de vista previa local:<br/>Confirmar y enviar"]
    U2 --> S1["Validar PDF: no cifrado,<br/>páginas > 0, ≤ 5 MiB + SHA-256"]
    S1 --> G1{"¿Válido?"}
    G1 -- "No" --> E1(["Rechazo 400/422"])
    G1 -- "Sí" --> S2["Guardar en storage_data +<br/>emitir evento SignalR"]
    S2 --> R1["Revisor inspecciona en visor<br/>con presencia en vivo"]
    R1 --> G2{"Dictamen SGC"}
    G2 -- "Observado" --> U3["Ver motivo obligatorio<br/>y corregir PDF"] --> U2
    G2 -- "Salida No Conforme" --> P1["Abrir y cerrar PNC<br/>(/quality/pnc)"] --> U3
    G2 -- "Aprobado" --> S3["Persistir dictamen + audit_logs +<br/>actualizar Matriz y 911.10"] --> E2(["Hito acreditado"])
```

---

## 5. Procesos Propuestos a Futuro (Identificados Explícitamente como Propuestos)

En cumplimiento estricto de las reglas de modelado, las siguientes capacidades **NO forman parte del flujo actual en producción** y se registran únicamente como **evoluciones propuestas de mejora continua (*Continual Improvement* ITIL 4)**:

1. **[PROPUESTO — Fase Futura] Portal Externo de Firma o Buzón Directo para Empresas/Dependencias:** Actualmente los supervisores externos no inician sesión en el SI-SSPP (el rol `company_supervisor` fue retirado deliberadamente por seguridad y simplicidad operativa); un portal acotado con enlace firmado de un solo uso permitiría a la empresa depositar directamente su Oficio `CA` en la cola de revisión.
2. **[PROPUESTO — Fase Futura] Sincronización Bidireccional Automática con Servicios Escolares (SII):** Actualmente la consulta hacia afuera se expone mediante `GET /api/v1/institutional/*` (`X-Api-Key`) y el envío de actas se registra administrativamente (`send_school_act`); se propone un conector bidireccional para actualizar créditos del padrón nocturnamente sin carga manual de Excel.
