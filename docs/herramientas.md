# OCR, comprimir y formularios

Tres herramientas que trabajan sobre el documento abierto. Están en la barra del editor de
Windows, junto a «Dividir…».

## Reconocer texto (OCR)

Convierte un PDF escaneado (una foto o un escaneo sin capa de texto) en texto que se puede
copiar, buscar o guardar.

- Usa el motor **Windows.Media.Ocr**, que ya viene con Windows: no hay que instalar nada, no
  hace falta internet y no añade dependencias al proyecto.
- Reconoce en los idiomas que tenga instalados el sistema. Si no aparece el español, se añade
  en **Configuración → Hora e idioma → Idioma y región**.
- Al pulsar **OCR…**, el programa pregunta si se reconoce solo la página actual o el documento
  completo. Después pide dónde guardar el `.txt` y muestra el texto reconocido.
- Trabaja a 220 ppp, que es suficiente para texto de 8-9 pt. Si el escaneo está torcido o muy
  borroso, el resultado empeora: el OCR no corrige la perspectiva.

## Comprimir

Reduce el peso del archivo volviendo a dibujar cada página como una imagen JPEG (110 ppp,
calidad 55) y reconstruyendo el PDF con el tamaño de página original.

- Sirve para escaneos y documentos con muchas fotos, que es donde se gana el 80-90 %.
- **El texto deja de poder seleccionarse** y la calidad baja: es una copia para enviar, no el
  archivo de trabajo. El original no se toca; se guarda un archivo nuevo (`-comprimido.pdf`).
- Si el resultado pesa más que el original, el programa lo dice y no lo disimula: ese documento
  ya estaba optimizado y comprimirlo solo empeora la calidad.

## Rellenar un formulario

Pulsa **Formulario…** y aparece la lista de campos del documento con su nombre, su tipo y la
página en la que están. Escribes los valores y pulsas «Rellenar».

- Los valores se guardan como anotaciones de formulario reales (`/V` en el widget), así que los
  ve cualquier lector: Acrobat, Edge, Chrome, Foxit.
- En las casillas escribe **sí** para marcarla y **no** para dejarla vacía. También acepta
  `1`/`0`, `true`/`false`, `x` y `on`/`off`.
- Solo se rellenan los campos que ya existen. Crear campos nuevos, o firmar un campo de firma,
  es otra cosa y todavía no está.
- El documento se guarda cuando tú guardas: rellenar no cambia el archivo hasta entonces.

Detalle de implementación: los campos se leen del diccionario de cada widget (`/T`, `/V`, `/FT`)
en lugar de usar `FPDFAnnot_GetFormField*`. Esas funciones necesitan un entorno de formularios
(`FPDFDOC_InitFormFillEnvironment`) y sin él el proceso revienta; se comprobó en ejecución. El
recorrido por el diccionario no necesita nada de eso y hace lo mismo para leer y escribir.

Comprobado de punta a punta: se rellena un PDF de prueba, se guarda con `FPDF_SaveAsCopy` y, al
volver a abrirlo, los valores siguen ahí (`nombre = 'Carlos prueba'`, `acepto = 'Yes'`).
