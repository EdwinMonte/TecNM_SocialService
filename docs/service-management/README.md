# Gestión de Servicios de TI (ITSM) — TecNM SSPP

Documentación integral de **Gestión de Servicios de Tecnologías de la Información** del **Sistema Institucional de Servicio Social y Prácticas Profesionales (SI-SSPP)** del **Tecnológico Nacional de México — Campus Monclova (`05DIT0001V`)**, elaborada conforme a las buenas prácticas de **ITIL 4**, **ISO/IEC 20000-1:2018**, **OMG BPMN 2.0** y el **Sistema de Gestión de la Calidad (SGC ISO 9001:2015)** para los requerimientos de la asignatura **3.1. Fundamentos de Gestión de Servicios de TI (`IFE-1014`)**.

---

## Mapa Documental del Módulo ITSM

| Sección | Documento | Contenido Principal |
| :---: | :--- | :--- |
| **2.1** | [`01-modelado-servicio-ti.md`](./01-modelado-servicio-ti.md) | Modelado del SI-SSPP como servicio de TI institucional (propósito, alcance, actores/RACI, necesidades resueltas, procesos soportados, co-creación de valor *Utilidad + Garantía* e indicadores cuantitativos de valor). |
| **2.2** | [`02-catalogo-servicios-sla.md`](./02-catalogo-servicios-sla.md) | Catálogo formal de servicios (`CS-01` a `CS-07`), dependencias (OLAs/UCs) y Acuerdos de Nivel de Servicio (SLA): Disponibilidad (`99 %`), Tiempo de Respuesta (`≤ 2 s`), justificación técnica real de **RTO** y **RPO**, métodos de medición, atención a incumplimientos y separación entre objetivos comprometidos vs. resultados medidos. |
| **2.3** | [`03-procesos-negocio-bpmn.md`](./03-procesos-negocio-bpmn.md) | Modelado formal de procesos de negocio (**BPMN 2.0**) de Servicio Social, Prácticas Profesionales y Revisión Documental / PNC, con vistas visuales integradas y archivos XML editables compatibles con Camunda Modeler y `bpmn.io`. |
| **2.3 (XML)** | [`bpmn/`](./bpmn/) | Archivos editables estándar **OMG BPMN 2.0** con diagramación `bpmndi` completa: [`proceso-servicio-social.bpmn`](./bpmn/proceso-servicio-social.bpmn), [`proceso-practicas-profesionales.bpmn`](./bpmn/proceso-practicas-profesionales.bpmn) y [`proceso-revision-documental-pnc.bpmn`](./bpmn/proceso-revision-documental-pnc.bpmn). |
| **2.4** | [`04-gestion-incidentes-solicitudes.md`](./04-gestion-incidentes-solicitudes.md) | Procedimiento formal de Gestión de Incidentes Operativos y Solicitudes de Servicio: ciclo de vida completo, matriz `Impacto × Urgencia` (`P1–P4`), niveles de soporte (`N1–N3`), diagnóstico técnico, escalamiento y tiempos objetivo (MTTA/MTTR). |
| **2.5** | [`05-plan-gestion-cambios.md`](./05-plan-gestion-cambios.md) | Plan de Gestión de Cambios y Despliegues: clasificación de RFCs, evaluación de riesgos, pruebas previas, respaldos pre-migración, estrategia de contenedores y BD PostgreSQL 19, rollback, ventanas de mantenimiento y análisis técnico para despliegues sin interrupciones (*Zero-Downtime*). |

---

## Trazabilidad con la Arquitectura y Operación Real del Sistema

Toda la documentación de este directorio refleja las capacidades reales implementadas en el repositorio:

- **Arquitectura y Seguridad:** [AUTH.md](../architecture/AUTH.md), [BACKEND_ARCHITECTURE.md](../architecture/BACKEND_ARCHITECTURE.md), [FRONTEND_ARCHITECTURE.md](../architecture/FRONTEND_ARCHITECTURE.md) y [deployment-security-resources.spec.md](../specs/deployment-security-resources.spec.md).
- **Persistencia, Auditoría y Respaldos:** [database-resilience-audit.spec.md](../specs/database-resilience-audit.spec.md) y [DISASTER_RECOVERY.md](../operations/DISASTER_RECOVERY.md).
- **Despliegue Automatizado Institucional:** [DEPLOY_DEBIAN13.md](../operations/DEPLOY_DEBIAN13.md) y [`scripts/deploy-server.sh`](../../scripts/deploy-server.sh).
- **Contratos Funcionales de Dominio:** [social-service.spec.md](../specs/social-service.spec.md), [internships.spec.md](../specs/internships.spec.md), [document-workflow-v2.spec.md](../specs/document-workflow-v2.spec.md), [document-templates.spec.md](../specs/document-templates.spec.md), [quality.spec.md](../specs/quality.spec.md) y [reports.spec.md](../specs/reports.spec.md).
