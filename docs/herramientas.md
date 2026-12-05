# OCR y comprimir

Dos herramientas que trabajan sobre el documento abierto. Están en la barra del editor de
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
