# Etiquetas 4×6: detección, recorte e impresión

πDF está pensado para el caso real de tener una etiqueta de 4×6 pulgadas dentro de
una hoja grande (carta, A4) y necesitar imprimirla en la impresora de etiquetas sin
recortar a mano ni mover reglas.

## Cómo funciona

1. **Detección por proporción.** Una etiqueta 4×6 tiene una proporción de 2:3
   (0,667). πDF analiza el contenido de cada página y busca bloques con esa
   proporción, en vertical o en horizontal.
2. **Recorte exacto.** El recorte se ajusta a la proporción de la etiqueta
   *expandiendo* el área, nunca recortando contenido. Si el contenido ya mide
   288×432 pt, el recorte es exactamente ese: **escala 1:1**, sin reescalar códigos
   de barras.
3. **Extracción vectorial.** El resultado es un PDF nuevo con páginas de 4×6
   pulgadas exactas. El contenido se transforma con PDFium (objetos y anotaciones),
   no se rasteriza, así que el texto sigue siendo texto.
4. **Impresión a tamaño exacto.** Al imprimir se rasteriza a la resolución de la
   impresora y se coloca en una página del tamaño del papel, con el tamaño de medio
   correcto en el *print ticket*, para que el controlador no reescale.

## Estrategia de detección

| Paso | Cuándo se aplica | Resultado |
|---|---|---|
| Página completa | La página mide lo mismo que la etiqueta y tiene su proporción | 1 etiqueta, confianza 97 % |
| Cuadrícula | La hoja tiene huecos en blanco que la dividen en celdas | Una etiqueta por celda |
| Contenido | Todo el contenido de la página forma un bloque con la proporción | 1 etiqueta |
| Bloque de contenido | El contenido se agrupa en bloques conectados y uno tiene la proporción | Una etiqueta por bloque |
| Ventana | Opcional (`EnableWindowFallback`), desactivado por omisión | Último recurso |

**Por qué la ventana está desactivada:** aceptar «cualquier bloque con proporción
2:3» confunde el bloque de texto de una página A4 con una etiqueta. Se comprobó con
un caso real y se optó por no generar falsos positivos.

### La página tiene que ser una hoja de etiquetas

Ni la proporción ni el tamaño bastan: en un documento real una columna de texto, un
párrafo o una cabecera pueden medir casi lo mismo que una etiqueta 4×6. Por eso,
antes de aceptar los candidatos, πDF comprueba **cuánta tinta de la página queda
fuera** de los recortes (`MaximumOutsideInkRatio`, 0,35):

- Una hoja de etiquetas es un soporte casi vacío con las etiquetas encima: toda su
  tinta cae dentro de los recortes, así que el valor es bajo y se aceptan.
- Un documento reparte la tinta por toda la página (cabecera, columnas, pie): el
  valor se dispara y no se devuelve ninguna etiqueta.

Se mide con el umbral de estructura, así que las marcas de agua y los fondos claros
no cuentan como contenido alrededor. Con esto, un PDF de 32 páginas de texto que
antes marcaba entre 5 y 15 etiquetas inexistentes ahora da **0**, y las etiquetas
reales (eBay, Temu, Home Depot, hojas de devolución con marca de agua) se siguen
detectando.

### Detección por bloques y marcas de agua

Los PDF que salen de un editor con marca de agua (EaseUS, Adobe, generadores de
pruebas) son el caso más difícil: la marca de agua cruza la hoja y une la etiqueta
con el resto del contenido, así que su proporción se pierde.

πDF lo resuelve en dos pasos:

1. **Umbral de estructura más exigente** (`StructureThreshold`, 160). Las marcas de
   agua y los fondos son grises: por debajo de ese umbral dejan de contar como
   tinta, así que no unen la etiqueta con el resto de la hoja. El umbral normal
   (`InkThreshold`, 245) se sigue usando para medir la extensión real del contenido.
2. **Bloques conectados.** Con el mapa de estructura se dilata la tinta unos píxeles
   y se buscan regiones conexas; cada región con proporción 2:3, tamaño plausible y
   densidad mínima es una etiqueta candidata.

Comprobado con una etiqueta real de devolución de eBay (hoja carta, etiqueta
apaisada de 379×273 pt y dos marcas de agua del editor): antes de este cambio no se
detectaba nada; ahora se detecta **una** etiqueta y se descartan las marcas de agua.
Esa misma etiqueta se imprimió correctamente en una **CX418** con `--print`, sin
recortar a mano y sin girar el papel.

Parámetros que se pueden ajustar:

| Opción | Por omisión | Para qué |
|---|---|---|
| `LabelSize` | 4×6 in (288×432 pt) | Tamaño buscado. También acepta 100×150 mm y A6 |
| `AspectTolerance` | 0,08 | Tolerancia de proporción (±8 %) |
| `Margin` | 0 | Margen extra alrededor del contenido |
| `GutterInches` | 0,12 | Separación mínima entre etiquetas |
| `MinimumSidePoints` | 72 | Evita detectar marcas pequeñas |
| `PreferNaturalSize` | sí | Exige que el tamaño se parezca al de la etiqueta |
| `AnalysisDpi` | 100 | Resolución del análisis (velocidad) |
| `EnableBlockDetection` | sí | Detección por bloques conectados |
| `StructureThreshold` | 160 | Umbral para agrupar bloques (ignora marcas de agua) |
| `BlockDilationPixels` | 4 | Unión de trazos separados dentro de un bloque |
| `MinimumBlockDensity` | 0,02 | Descarta bloques casi vacíos |
| `MaximumOutsideInkRatio` | 0,35 | Tinta máxima que puede quedar fuera de las etiquetas |

Para ver por qué una etiqueta no se detecta:

```powershell
pidf diagnose factura.pdf --page 1
```

## Recorte manual: arrastrar sobre la hoja

Si la detección automática no encuentra la etiqueta (por ejemplo, un escaneo con
manchas o una etiqueta sin márgenes), se puede marcar a mano:

1. Pulsa el icono de **Recortar zona** en la columna de herramientas de la izquierda.
2. Arrastra un rectángulo sobre la hoja. Se ve en azul con borde punteado.
3. Aparece un panel con el tamaño en puntos y pulgadas y tres acciones:
   **Imprimir etiqueta**, **Guardar PDF…** y **Copiar**.

Con **Ajustar a etiqueta** marcado (por omisión), la zona se expande hasta la
proporción exacta del tamaño configurado, sin recortar nada de lo seleccionado. Si
se desmarca, se respeta la zona tal cual se dibujó.

Comportamiento de la geometría (cubierto por pruebas):

- Un arrastre que se sale de la página se **recorta** en el borde, no se deforma.
- Un arrastre cuadrado o más alto que ancho se trata como etiqueta vertical; solo
  cuando es claramente más ancho que alto se usa la versión apaisada.
- El recorte nunca deja de respetar la proporción pedida.

## En la aplicación

**Etiquetas…** (Ctrl+L) abre el asistente:

1. Elige el tamaño de etiqueta y, si quieres, el margen.
2. Elige la impresora de etiquetas. **No es obligatorio**: si no eliges ninguna se
   usa la predeterminada de Windows. La elección se recuerda entre sesiones.
3. Pulsa **Escanear**. Aparecen todas las etiquetas del documento con su miniatura.
4. Revisa y desmarca las que no quieras.
5. **Imprimir etiquetas**, **Guardar PDF…** o **Guardar PNG…**.

También hay acciones por etiqueta: **Guardar esta…** y **Copiar imagen**.

## Desde la línea de comandos

```powershell
# Ver qué etiquetas hay (sin guardar nada)
pidf labels factura.pdf

# Ver por qué una página no se detecta (bloques de contenido y veredicto)
pidf diagnose factura.pdf --page 1

# Guardar un PDF con todas las etiquetas, una por página de 4×6
pidf labels factura.pdf --out salida

# Un archivo por etiqueta, con PNG a 300 ppp
pidf labels lote.pdf --out salida --separate --png

# Detectar y enviar directamente a la impresora de etiquetas
pidf labels lote.pdf --print --printer "Zebra ZD421"

# Conservar la orientación original (sin girar a vertical)
pidf labels lote.pdf --out salida --no-rotate

# Recortar un área concreta (en puntos) a 4×6
pidf crop entrada.pdf etiqueta.pdf --rect 100,120,288,432

# Imprimir un PDF ya recortado
pidf print etiqueta.pdf --printer "Zebra ZD421" --size 4x6

# Ver las impresoras y cuáles parecen de etiquetas
pidf printers
```

Códigos de salida: `0` correcto, `1` uso incorrecto, `2` error del motor PDF,
`3` archivo inexistente, `4` error de entrada/salida, `5` no se encontraron
etiquetas, `6` fallo de impresión.

## Impresión: decisiones

- **La impresora es una preferencia, no una obligación.** Siempre se puede cambiar
  en el asistente; si no hay ninguna guardada, se usa la predeterminada.
- **Tamaño exacto.** Se busca un tamaño de papel compatible en las capacidades de la
  impresora (tolerancia del 5 %); si no existe, se pide uno personalizado de 4×6.
- **Rotación automática.** Si la etiqueta viene apaisada dentro de una hoja vertical
  (el caso normal de eBay, UPS y USPS) se gira 90° para que salga derecha y siempre
  en una página del tamaño configurado. Con `--no-rotate`, o con
  `RotateToFitLabel = false`, se conserva la orientación original.
- **Sin escalado del controlador.** El contenido ya viene al tamaño del papel, así
  que el controlador no necesita «ajustar a la página».

## Limitaciones conocidas

- Una etiqueta **sin márgenes** pegada al borde de la hoja puede confundirse con el
  bloque de texto de la página; en ese caso el asistente permite revisar y
  desmarcar, o usar el recorte manual.
- Las páginas giradas se soportan (se comprobó con `/Rotate 90`) y el contenido se
  endereza al extraer.
- El recorte manual siempre entrega una página del tamaño de etiqueta; para
  conservar la escala original hay que usar el asistente con
  `CropMode = KeepOriginalScale`.
- Si el PDF está **girado** y además la etiqueta está rotada dentro de la hoja, la
  orientación final puede requerir `--no-rotate` y girar la página a mano.
