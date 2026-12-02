# Política de seguridad

## Versiones soportadas

Solo la última versión publicada recibe correcciones de seguridad.

## Cómo reportar una vulnerabilidad

**No abras un issue público.** Usa *Security → Report a vulnerability* en el
repositorio de GitHub (avisos de seguridad privados). Incluye:

- Versión de πDF y de Windows.
- Pasos para reproducirlo y, si es posible, el archivo que lo provoca.
- Impacto que crees que tiene.

Recibirás respuesta en cuanto sea posible. Si el informe es válido, se publicará
un aviso y una corrección, y se te acreditará salvo que prefieras lo contrario.

## Alcance

Interesan especialmente los fallos que permitan:

- Ejecutar código o escapar del proceso al abrir un PDF malicioso (parser propio,
  PDFium, OCR).
- Saltarse el cifrado o los permisos de un documento.
- Falsificar o invalidar firmas sin que la interfaz lo detecte.
- Dejar contenido "redactado" recuperable en el archivo.

## Compromisos del proyecto

- Sin telemetría por defecto.
- Las únicas conexiones de red son: el servidor de sellado de tiempo al firmar (si
  se elige), la descarga de idiomas OCR y la comprobación manual de actualizaciones.
- Las versiones publicadas incluyen SBOM y sumas de verificación.
