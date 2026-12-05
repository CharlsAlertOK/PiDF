# OCR, comprimir, formularios y otras herramientas

El editor de Windows se organiza en pestañas, como un navegador: arriba lo que vale en cualquier
momento y debajo las herramientas de la pestaña abierta. Nunca hay un menú escondido con todo
mezclado.

- **Barra superior** (siempre visible, con fondo opaco): abrir, guardar, guardar como e imprimir a
  la izquierda; buscar y zoom a la derecha.
- **Pestañas**: **Ver** (la que se abre por defecto), **Editar**, **Comentar**, **Página**,
  **Proteger**, **Convertir** y **Nube**. Cada una descubre debajo su barra de iconos grandes con
  la etiqueta debajo, y los que se quedan activos (anotar, recortar, redactar) se marcan en color
  de acento.
- **Barra de estado** (abajo): página anterior/siguiente, número de página y el mensaje de
  estado.

| Pestaña | Qué hay |
|---|---|
| **Ver** | Buscar, miniaturas, ajustar al ancho, página anterior/siguiente, propiedades |
| **Editar** | Texto, tapar, mover imagen, insertar imagen, marca de agua, numerar, campo, firma, aplanar, rellenar, insertar PDF |
| **Comentar** | Resaltar, subrayar, tachar, recuadro, nota, flecha, lápiz, firmar, exportar e importar XFDF |
| **Página** | Recortar zona, girar a izquierda y derecha, subir, bajar, eliminar, extraer, dividir, unir |
| **Proteger** | Contraseña (AES-256 con permisos), redactar, firmar con certificado, comprobar firmas |
| **Convertir** | Comprimir, limpiar, imágenes a PDF, OCR, guardar como PNG, guardar texto, comparar |
| **Nube** | Impresión remota, etiquetas 4×6 |

## Editar el contenido

Editar un PDF de verdad es difícil: el texto no está guardado como palabras sueltas, sino como
dibujos en un flujo de datos. Por eso πDF hace lo mismo que se ha hecho siempre en papel:
**tapa y escribe encima**.

| Herramienta | Qué hace |
|---|---|
| **Texto** | Arrastra el recuadro y escribe. Eliges tamaño y color, y puedes poner varias líneas |
| **Tapar** | Cubre el recuadro con blanco. No borra lo que hay debajo (para eso está **Redactar**) |
| **Mover imagen** | Arrastra una imagen que ya está en la página y se queda donde la sueltes |
| **Imagen** | Inserta una imagen nueva (logotipo, firma escaneada, sello) |

El orden natural para corregir un dato es: **Tapar** el texto viejo y luego **Texto** encima. El
resultado se guarda como contenido real del archivo: lo ven todos los lectores y el texto nuevo se
puede buscar y copiar.

- Tapar **no** elimina nada: si alguien extrae el texto del PDF, el original sigue ahí. Para que
  desaparezca de verdad hay que usar **Proteger → Redactar**, que sí borra.
- Al mover una imagen, la herramienta se apaga sola para no arrastrar otras sin querer.

## Reconocer texto (OCR)

Convierte un PDF escaneado (una foto o un escaneo sin capa de texto) en texto que se puede
copiar, buscar o guardar.

- Usa el **motor propio de πDF: Tesseract 5** (Apache-2.0), que viaja con la aplicación. No
  necesita internet, no depende de los paquetes de idioma de Windows y funciona igual en
  cualquier equipo.
- Los datos de idioma están en `tessdata` junto al ejecutable. Se descargan en desarrollo con
  `pwsh build/fetch-tessdata.ps1` (por defecto español e inglés; se pueden pedir más).
- Si faltan esos datos, usa el **OCR de Windows** como respaldo, así que la función no se
  queda sin motor.
- Reconoce en el idioma del sistema si está instalado; si no, en español y luego en inglés.
- **Detecta el idioma solo** cuando se lo pides: prueba los idiomas instalados con la primera
  página y se queda con el que reconoce con más confianza.

Después de reconocer, ofrece **añadir una capa de texto invisible** al PDF: cada palabra
reconocida se escribe encima, sin pintar, ajustada a su caja. El documento se puede buscar y
seleccionar y se sigue viendo igual que el escaneo.

- La capa se escribe en la página donde va (texto invisible), así que la ven todos los lectores.
- El texto reconocido de cada palabra se escala al ancho exacto de su caja para que la selección
  con el ratón caiga donde debe.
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

## Insertar páginas de otro PDF

**Insertar…** mete todas las páginas de otro archivo justo detrás de la página en la que estás.
Es distinto de **Unir…**, que siempre añade al final.

- Sirve para intercalar un anexo en medio de un contrato, o para meter una hoja escaneada en su
  sitio sin rehacer el documento.
- El resultado se reconstruye importando las páginas por tandas en orden. Nota de
  implementación: `ImportPages` dentro del documento ya cargado y con índice **no aplica los
  cambios** en este PDFium (el documento se quedaba con las páginas de antes); construir un
  documento nuevo e importar por tandas sí funciona, y es lo que hace `PdfPageOperations.Insert`.
- En la línea de comandos: `pidf insert <salida.pdf> <documento.pdf> <insertar.pdf> --after 2`.

## Comparar dos versiones

**Comparar…** pide otro PDF y enseña un informe página a página con las líneas que solo están en
el documento abierto (en rojo, con «−») y las que solo están en el otro (en verde, con «+»).

- Compara **texto**, no aspecto: dos escaneos sin capa de texto saldrán siempre iguales. Para
  esos casos, primero OCR.
- También está en el CLI: `pidf compare a.pdf b.pdf`.

## Imágenes a PDF

**Imágenes a PDF…** pide una o varias imágenes (PNG, JPG, BMP, TIFF) y crea un PDF con una página
por imagen, conservando la proporción a 96 ppp.

- Las imágenes se recodifican a JPEG (calidad 88) porque el PDF las guarda así. Si vienen de un
  PNG con transparencia, el fondo sale blanco.
- Al terminar, el PDF se abre solo para que lo veas.

## Notas con autor y fecha

La herramienta **Nota** pide el comentario en un cuadro de texto y guarda:

- el autor en `/T`, que es el campo estándar de la anotación (los visores lo enseñan en el panel
  de comentarios), y
- el texto como «usuario · fecha» seguido del comentario, para que se lea aunque el visor no
  muestre el panel.

El autor es el usuario de Windows de la sesión.

## Marca de agua

**Marca de agua…** escribe un texto en todas las páginas (o en las que elijas) con el ángulo,
el tamaño y la opacidad que pidas.

- El texto se escribe **dentro** de la página, no como anotación: se ve en cualquier lector, se
  imprime y se puede buscar.
- Se puede aplicar a todas las páginas, solo a la actual, a las impares o a las pares.
- Se encoge solo si el texto es tan largo que no cabría en el ancho de la página.
- El color es gris y la opacidad por defecto del 18 %, para leer sin tapar el contenido.

## Numerar páginas

**Numerar páginas…** añade el número con el formato que escribas: `{n}` es el número y
`{total}` el total del documento. Por ejemplo `{n} / {total}` o `Página {n} de {total}`.

- Seis posiciones: pie o cabecera, a la izquierda, centrado o a la derecha.
- Se puede empezar a contar en otro número (útil al unir documentos).

## Firma dibujada

**Firma dibujada** abre un recuadro para firmar con el ratón. Al aceptar:

- la firma se estampa como **trazo real** (anotación de tinta) en la página actual, ocupando un
  cuarto del ancho y centrada;
- si marcas «Recordar esta firma», se guarda en tu equipo
  (`%LOCALAPPDATA%\PiDF\firma.json`) y la próxima vez puedes reutilizarla sin dibujarla otra vez.

La firma se guarda como anotación, así que cualquier lector la ve. No es una firma
criptográfica: para eso hace falta un certificado, que está en el módulo 3 del catálogo.

## Proteger con contraseña

**Proteger con contraseña (AES-256)…** cifra el documento:

- Pide una **contraseña de apertura**: sin ella, el PDF no se abre en ningún lector.
- La **contraseña del propietario** es opcional y sirve para cambiar los permisos después.
- Puedes decidir qué puede hacer quien lo abra: imprimir (y en alta calidad), copiar texto e
  imágenes, modificar el contenido, añadir anotaciones, rellenar formularios y reorganizar
  páginas.

El cifrado es **AES-256** (revisión 6 del estándar de PDF), el que usan las versiones actuales
de Adobe, Edge y Foxit. El archivo original no cambia hasta que guardes, y **si pierdes la
contraseña no hay forma de recuperar el documento**.

## Insertar una imagen

**Insertar imagen en la página…** añade un logo, un sello o una firma escaneada (PNG, JPEG, BMP
o GIF) en el centro de la página actual:

- Se escala al tercio del ancho de la página sin deformarse.
- Va dentro del contenido de la página, así que se imprime y se ve en cualquier lector.
- El contenido que ya tenía la página se conserva intacto.

## Crear un campo de formulario

El icono **Campo de formulario** (la ficha) sirve para añadir campos a un PDF que no los tiene:

1. Pulsa el icono y arrastra sobre la página para marcar dónde va el campo.
2. Pulsa **Crear campo** y elige el nombre y el tipo (texto o casilla de verificación).
3. El campo se escribe como un campo real de AcroForm, con su apariencia, así que se puede
   rellenar después con **Rellenar formulario…** o con cualquier lector.

- El nombre es la clave con la que se rellena; conviene que no tenga espacios.
- Los campos de texto llevan Helvetica, que todos los lectores tienen sin incrustar nada.

## Firmar con certificado digital

Es la firma de verdad: la que demuestra que el documento no se ha tocado después. Además del
sello visible en la página, el PDF lleva dentro una firma **PKCS#7 detached con SHA-256** hecha
con tu certificado.

- **Pestaña Proteger → Certificado**, y arrastra el recuadro donde quieres que aparezca la firma.
- El certificado puede ser un archivo `.pfx` o `.p12`, o uno **del almacén de Windows**
  (*Buscar en el almacén de Windows…*): aparecen los que tienen clave privada, con su nombre y su
  fecha de caducidad.
- Puedes indicar el motivo («Conformidad», «Recibí conforme»…) y el lugar; se guardan dentro de
  la firma y cualquier lector los muestra.
- **Sello de tiempo (opcional)**: si indicas un servidor RFC 3161 (por ejemplo
  `http://timestamp.digicert.com`), la firma sigue siendo válida aunque el certificado caduque,
  porque queda probado cuándo se firmó. Es lo que se llama PAdES B‑T.

### Comprobar las firmas

**Pestaña Proteger → Comprobar firmas** dice, sin adornos, qué hay:

| Estado | Qué significa |
|---|---|
| **Válida y con certificado de confianza** | Todo cuadra y el certificado es de una autoridad reconocida por Windows |
| **Válida, con certificado propio** | La firma cuadra, pero el certificado no está en la lista de confianza (es normal con uno autofirmado) |
| **Válida, pero el documento cambió después de firmar** | Alguien tocó el archivo después: la firma ya no protege nada |
| **La firma no cuadra** | El archivo no es el que se firmó |

Para cada firma se ven el firmante, la fecha, el motivo, el lugar, quién emitió el certificado,
hasta cuándo vale y si lleva sello de tiempo.

> La firma cubre **todo el archivo menos su propio hueco**. Si después editas el documento, aunque
> sea para añadir una anotación, la firma deja de ser válida. Firma al final.

## Limpiar el documento

**Pestaña Convertir → Limpiar** reescribe el PDF y se queda solo con lo que de verdad se usa:
quita objetos huérfanos, comprime los flujos de contenido y unifica la estructura.

- Sirve para adelgazar archivos que han pasado por muchos programas.
- **El texto sigue siendo seleccionable** y las imágenes no se tocan: no es lo mismo que
  **Comprimir**, que convierte cada página en una foto (y por eso pesa menos, pero pierde el texto).

## Propiedades del documento

**Pestaña Ver → Propiedades** muestra:

- páginas, página actual y tamaño en puntos y milímetros, con la rotación;
- cuántas anotaciones y objetos de contenido tiene la página que estás viendo;
- el título, autor, asunto, palabras clave, creador y productor del PDF, y las fechas de
  creación y modificación;
- el tamaño del archivo y su ruta.

## Anotaciones en XFDF

**Pestaña Comentar → Exportar XFDF** guarda todos los comentarios del documento
en un archivo `.xfdf`, que es el formato que intercambian Adobe Acrobat, Foxit y otros lectores.

- Se exportan el tipo, la posición, el color, la opacidad, el autor y el texto de cada
  anotación, y los trazos de la firma dibujada (cada trazo como una anotación de tinta).
- **Importar anotaciones (XFDF)…** hace lo contrario: las escribe en el documento actual. Las
  que apuntan a páginas que no existen se descartan y se avisa.
- Así se puede revisar un PDF en otro equipo, mandar los comentarios aparte o recuperar una
  revisión que se perdió.

## Redactar

El icono **Redactar** (la goma de borrar) sirve para eliminar contenido de verdad:

1. Pulsa el icono y arrastra sobre la zona que quieres borrar.
2. Aparece una barra con el tamaño de la zona y el botón **Redactar**.
3. Al confirmar, el texto y las imágenes de esa zona se **borran del archivo** (no se tapan) y
   el hueco se cubre con un recuadro negro.

- Se puede comprobar: después de redactar, ese texto ya no aparece al extraer el texto del PDF.
- La zona se ajusta al objeto completo: si el texto empieza un poco antes del recuadro, se borra
  la línea entera.

## Aplanar formulario

**Aplanar formulario** fija los campos y las anotaciones dentro de la página: dejan de poder
editarse y se ven igual en cualquier lector. Pide confirmación porque no se puede deshacer (el
archivo original solo cambia al guardar).
