# Gratis para editar, de pago para imprimir a distancia

πDF es un proyecto de **Tech Solutions LLC**, que es su autora y titular: el programa, la web
`pidf.app` y el servicio de nube. La licencia GPL-3.0 mantiene el código libre para cualquiera.

## Qué es gratis y qué no

πDF es **software libre con licencia GPL-3.0**: el programa completo se puede usar,
copiar, estudiar y modificar sin pagar nada. Lo que se vende es **el servicio en la
nube**, porque ese no vive en el ordenador del usuario sino en un servidor que hay
que mantener.

| Función | Gratis | Puntos | Ilimitado |
|---|---|---|---|
| Abrir, ver, buscar texto, miniaturas | ✔ | ✔ | ✔ |
| Organizar páginas: mover, borrar, girar, unir, dividir, extraer | ✔ | ✔ | ✔ |
| Recortar y detectar etiquetas 4×6 | ✔ | ✔ | ✔ |
| Imprimir en las impresoras de tu equipo | ✔ | ✔ | ✔ |
| Anotar, firmar, formularios, OCR | ✔ | ✔ | ✔ |
| Imprimir a distancia desde otro dispositivo | — | ✔ (1 punto) | ✔ |
| Compartir impresoras con otras cuentas | — | ✔ (2 puntos) | ✔ |
| Misma cuenta en todos los equipos que quieras | — | ✔ | ✔ |
| Historial de 30 días en la nube con descarga | — | ✔ | ✔ |
| Restablecer contraseña y gestionar dispositivos | — | ✔ | ✔ |
| Tope mensual de páginas | — | según saldo | 2.000 (uso razonable) |

## Por qué el candado va en el servidor y no en la app

Al ser GPL-3.0, cualquiera puede quitar una comprobación del programa y recompilarlo:
eso es legal y no se puede prohibir. Por eso **la app no decide nada**: solo muestra el
estado. El que manda es Supabase.

`supabase/migrations/004_licenses.sql` crea:

- `licenses`: una fila por cuenta (`plan` → `free`/`pro`, `status`, `valid_until`, `seats`).
  **Sin fila, la cuenta es gratuita.**
- `has_premium(account_id)`: ¿está activa la licencia?
- `my_license()`: lo que consulta la app para mostrar «Plan gratuito» o «Plan con licencia».
- Dos disparadores que **no se pueden saltar** desde el cliente:
  - enviar un trabajo a la nube (`print_jobs`) sin licencia → error;
  - compartir una impresora (`printer_shares`) sin licencia → error.

Una cuenta no es solo la licencia: `my_license()` lee `account_members`, así que un
usuario recién registrado necesita **dos** filas, la de `accounts` y la de
`account_members`. De eso se encarga `supabase/migrations/005_account_on_signup.sql`, que
crea ambas al vuelo cuando Supabase registra al usuario y rellena los que ya existían.
Sin él, la web y la app mostrarían «Plan gratuito» para siempre aunque la licencia
estuviese puesta.

El cliente (Windows/Android) consulta `my_license()` con
`CloudPrintService.GetLicenseAsync` y lo muestra en la ventana de la nube. Si alguien
modifica la app para saltarse el aviso, el servidor le sigue diciendo que no.

Las cuentas que ya existían reciben una licencia de cortesía de un año, así que nada de
lo que funciona hoy se rompe.

## La web

La web y la app comparten **el mismo usuario y la misma contraseña**: Supabase Auth es
el que manda en las dos. Desde la web se gestiona la licencia (activar, renovar, ver
fecha de fin y dispositivos).

Lo que hay que montar, en orden:

1. **Registro, entrar, recuperar contraseña** → la propia API de Supabase Auth (gratis
   hasta 50.000 usuarios activos al mes).
2. **Panel de cuenta**: plan actual, fecha de fin, dispositivos conectados e historial.
3. **Pago**: Stripe. La cuenta que cobra es **Tech Solutions LLC (Florida, EE. UU.)**, así que las
   tarifas son las de EE. UU.: **2,9 % + 0,30 $** por tarjeta, más **0,7 %** de Stripe Billing por
   ser suscripción y **0,5 %** de Stripe Tax. Aquí es donde el «todo gratis» se acaba: ningún cobro
   electrónico es gratis, pero solo se paga comisión cuando alguien compra. (PayPal cobra
   2,99 % + 0,49 $: más caro; Paddle y Lemon Squeezy, 5 % + 0,50 $ aunque se encargan del
   impuesto.)
4. **Activación de la licencia**: un webhook de Stripe escribe en `licenses` y en `credit_ledger`
   con la clave de servicio (`service_role`), que **nunca** va en la app.

### Lo que hay que tener de Stripe

| Cosa | Para qué | Dónde se guarda |
|---|---|---|
| Cuenta de negocio activada | Cobrar de verdad (datos fiscales, cuenta bancaria, **Florida, EE. UU.** como origen) | Stripe |
| 5 precios (`price_…`) | Los planes de la tabla de arriba | tabla `plans` |
| `sk_live_…` · `sk_test_…` | Crear el pago desde el servidor | secretos de Supabase |
| `whsec_…` | Comprobar que el aviso viene de Stripe | secretos de Supabase |
| `pk_live_…` | Nada, si el pago se crea en el servidor | `web/config.js` (público) |
| Stripe Tax | Sales tax de EE. UU. e IVA/OSS de la UE | Stripe |
| Customer Portal (opcional) | Que el usuario cambie de plan o cancele solo | Stripe |

Para probar sin cobrar: tarjeta **4242 4242 4242 4242**, cualquier fecha futura, cualquier CVC.

Los **eventos** que hay que escuchar en el webhook: `checkout.session.completed`,
`customer.subscription.updated`, `customer.subscription.deleted` e `invoice.payment_failed`.

### Estado real (5 de diciembre de 2026)

El catálogo ya está creado en la cuenta **Pidf.app (Tech Solutions LLC)**, en dólares:

| Plan | Precio | `price_…` |
|---|---|---|
| Puntos | 1,99 $/mes · 19,99 $/año | `price_1UjQzWItT0zQfkmZGgFefNgZ` · `price_1UjQzWItT0zQfkmZxN1dYn3e` |
| Puntos sueltos | 4,99 $ (300 puntos) | `price_1UjR02ItT0zQfkmZqRtSvF3L` |
| Ilimitado | 3,99 $/mes · 29,99 $/año | `price_1UjR0XItT0zQfkmZyYRZytrz` · `price_1UjR0XItT0zQfkmZC10IK7L3` |

Los identificadores viven en la tabla `plans` (migración `007_plans.sql`), así que
cambiar un precio es cambiar una fila, no recompilar.

La conexión está hecha y probada de punta a punta: la clave secreta y el `whsec_`
del webhook están guardados en Supabase, el webhook está activo con los cinco
eventos, y una compra de prueba de 300 puntos creó su lote y su movimiento en el
libro (y un reintento del mismo aviso no duplicó nada). Los detalles, en
[`supabase/README.md`](../supabase/README.md).

## Los tres planes

| Plan | Precio | Qué incluye |
|---|---|---|
| **Gratis** | 0 $ | Todo lo que pasa en tu equipo, sin límite y sin cuenta |
| **Puntos** | **1,99 $/mes** (19,99 $/año) | 100 puntos al mes que se gastan al usar la nube |
| **Puntos sueltos** | **4,99 $ = 300 puntos** | Compra única, sin suscripción; valen 12 meses |
| **Ilimitado** | **3,99 $/mes** (29,99 $/año) | Uso razonable: hasta 2.000 páginas al mes |

- Los puntos de la suscripción **no se acumulan** de un mes a otro; los comprados duran un año.
- El **ilimitado** no es infinito: a partir de 2.000 páginas al mes se avisa y el exceso se cobra
  en puntos. Así una cuenta que automatiza miles de impresiones no deja sin servicio a las demás.
- Los precios son por **cuenta**, no por dispositivo: la misma cuenta puede estar abierta en todos
  los equipos que se quiera.

### Por qué tan barato

Lo que cuesta de verdad el servicio:

| Concepto | Coste |
|---|---|
| Supabase **gratis** (1 GB de archivos, 5 GB de salida, 50.000 usuarios) | **0 $** hasta unos 25.000 trabajos al mes |
| Supabase **Pro**, cuando se llena | 25 $/mes (100 GB de archivos, 250 GB de salida) |
| Cloudflare Workers y Pages | 0 $ hasta 100.000 peticiones al día (5 $/mes cuando se pasa) |
| Correo transaccional (Resend) | 0 $ hasta 3.000 al mes |
| Dominio | ~1 $/mes |
| **Fijo al empezar** | **≈ 1 $/mes** (solo el dominio) |
| **Fijo con Supabase Pro** | **≈ 25–30 $/mes** |
| Un trabajo enviado a imprimir (200 KB, 30 días, salida) | **~0,00002 $** |

Es decir: **el servicio puede arrancar sin coste fijo** y solo pasar a Supabase Pro cuando el uso
lo pida. Cada trabajo cuesta veinte milésimas de centavo, así que el precio no lo marca el consumo,
lo marca el servidor encendido.

Comisiones de cobrar (Stripe 2,9 % + 0,30 $ por tarjeta, más Billing 0,7 % y Tax 0,5 %; el sales
tax de EE. UU. se suma al precio, así que no sale del margen):

| | Puntos 1,99 $ | Ilimitado 3,99 $ |
|---|---|---|
| Precio | 1,99 $ | 3,99 $ |
| Comisión de Stripe (2,9 % + 0,30 $) | 0,36 $ | 0,42 $ |
| Billing + Tax (1,2 %) | 0,02 $ | 0,05 $ |
| **Queda** | **1,61 $** | **3,52 $** |
| Para cubrir los 25 $ de Supabase Pro | **16 suscriptores** | **8 suscriptores** |

Los 300 puntos sueltos (4,99 $, pago único) dejan **4,52 $**.

Con 1.000 suscriptores a 2,99 $ de media quedan unos **2.540 $/mes** después de comisiones
(~420 $, de los que **300 $ son el fijo de 0,30 $ por cobro**) e infraestructura (~29 $).

> **Impuestos**: en EE. UU. el sales tax se suma al precio y solo se cobra donde la empresa tiene
> presencia o supera el umbral del estado; Stripe Tax lo calcula y avisa de dónde hay que
> registrarse. A la UE no se cobra IVA hasta pasar los 10.000 € al año de ventas (unos 11.000 $)
> y darse de alta en el OSS.

> **Truco de coste:** los PDFs se pueden mover a **Cloudflare R2** (0,015 $/GB al mes y **salida
> gratis**) cuando el egreso de Supabase empiece a pesar. Ahí el coste por descarga desaparece.

### Comparación con lo que hay

Precios consultados en las páginas oficiales el 5 de diciembre de 2026. Como la cuenta que cobra
está en EE. UU., todo va en dólares; los que la competencia publica en euros van pasados a dólares
al cambio del día y marcados como aproximados.

| Servicio | Su plan de pago | Al mes |
|---|---|---|
| Adobe Acrobat Pro | ≈ 26–39 $/mes | **26–39 $** |
| Smallpdf Pro | 15 US$/mes · 10 US$/mes anual | 10–15 $ |
| Foxit PDF Editor | 10,99 US$/mes · 129,99 US$/año | ~11 $ |
| iLovePDF Premium | 9 US$/mes · 5 US$/mes anual | 5–9 $ |
| Sejda | 7,50 US$/mes · 63 US$/año | ~5–7,5 $ |
| PDF‑XChange Editor | 62 US$ una vez | ~5 $ el primer año |
| Stirling PDF (autoalojado) | 1 US$/usuario/mes | 1 $ + tu servidor |
| PDF24 · PDFgear | gratis | 0 $ |
| **πDF, puntos** | 1,99 $/mes | **1,99 $** |
| **πDF, ilimitado** | 29,99 $/año | **2,50 $** |

**Y ojo con los «ilimitados» de los demás**, que sí tienen trampa escrita en la letra pequeña:

| Servicio | Dice | En realidad |
|---|---|---|
| iLovePDF Premium | «procesamiento ilimitado» | tope de **4 GB por archivo** y la IA en **2.000 créditos** |
| Smallpdf Pro | «descargas ilimitadas» | la IA, a **50 MB / 100.000 palabras** |
| Sejda | «sin límite de páginas ni de horas» | **100 páginas de OCR**, 500 MB por archivo, 21 min por tarea |
| Foxit | — | IA en **300 créditos al mes** |

πDF también tiene un tope (2.000 páginas al mes en el ilimitado), pero **está escrito y no se
esconde**: pasado ese punto se avisa y el exceso se cobra en puntos, en vez de bloquear la cuenta.

Y con una diferencia que ninguno de los de pago tiene: **la edición en tu equipo es gratis para
siempre**; solo se paga la nube.

## Puntos: qué cuesta cada cosa

| Acción | Puntos |
|---|---|
| Enviar un trabajo a la nube | 1 |
| Por cada 10 páginas del trabajo | +1 |
| Imprimir en una impresora compartida por otra cuenta | +1 |
| Reintento por culpa del servidor | 0 |
| Reintento porque el equipo estaba apagado | 0 |

- Cada movimiento queda en un libro de cuentas (`credit_ledger`) que **no se puede editar ni
  borrar**: compras, gastos, devoluciones y caducidades.
- El saldo no se guarda «a mano»: se calcula sumando el libro, y el gasto se hace en una sola
  operación con bloqueo, así que dos envíos a la vez no pueden gastar el mismo punto dos veces.
- Si el servidor rechaza un trabajo después de cobrar los puntos, se **devuelven**.

## Dispositivos: todos los que quieras, pero con control

No hay límite de equipos por cuenta. Lo que sí hay es una lista clara y botones para cerrar:

- En **la web** (panel) y en **la app** (ventana Cuenta) aparecen todos los equipos con la cuenta
  abierta: nombre, plataforma, última conexión y cuál es el que estás usando.
- **Cerrar este equipo**: cierra la sesión del equipo seleccionado.
- **Cerrar las sesiones más recientes**: desde el equipo más antiguo, cierra todas las posteriores.
  Es lo que hace falta cuando alguien ha entrado en tu cuenta sin permiso: el equipo viejo tiene
  prioridad.
- **Cerrar todas menos esta**: el botón de pánico.

Cómo funciona por dentro: cada equipo guarda una clave propia, y la app pregunta al servidor al
arrancar y cada 15 minutos (`device_heartbeat`). Si esa clave está marcada como revocada, la app
borra la sesión y vuelve al inicio. Además, una función del servidor cierra los *refresh tokens* de
Supabase, así que el equipo no puede renovar la sesión ni aunque no abra la app.

## Comprar desde la app

Igual que en la web, sin tener que buscar la página:

1. En la app, **Cuenta → Comprar o renovar**.
2. Se abre la página de pago de Stripe en el navegador del sistema (la app nunca ve la tarjeta).
3. Al terminar, el navegador vuelve a la app con un enlace `pidf://licencia` (registrado por el
   instalador en Windows y por un filtro de intención en Android).
4. La app consulta su licencia y muestra el plan nuevo.
5. Si el enlace de vuelta no llega (navegador raro, antivirus…), la ventana de compra **consulta
   cada 3 segundos** y se cierra sola cuando el pago aparece.

Dentro de la Microsoft Store o de Google Play, la compra tiene que ir por sus compras integradas
(comisión del 15 %) y el recibo se valida en el servidor; fuera de la tienda, Stripe, que es más
barato.

## Legal (mínimo, no es asesoramiento)

- **Términos del servicio** y **política de privacidad** en la web (RGPD: datos de la
  cuenta y los PDF que pasan por la nube; los documentos se borran a los 30 días).
- La empresa que cobra es **Tech Solutions LLC (Florida, EE. UU.)**: facturación con Stripe y
  sales tax solo donde haya que registrarse. Si las ventas a la UE pasan de 10.000 € al año
  (≈ 11.000 $), toca darse de alta en el **OSS** para el IVA europeo.
- La GPL-3.0 obliga a publicar el código de la app, no el de la web ni el del servidor:
  el servicio puede ser privado.

## Cómo firmar la aplicación: las opciones, con lo que cuestan

Firmar es lo que hace que Windows (Smart App Control) deje de bloquear el programa.

| Opción | Coste | Qué piden | ¿Vale con cobrar el servicio? |
|---|---|---|---|
| **SignPath Foundation** | 0 $ | Proyecto FLOSS con licencia OSI, repositorio público, CI | La app es GPL-3.0 y sigue siendo gratis: **se puede pedir**. La aprobación no está garantizada, porque el servicio de pago puede levantar dudas |
| **Certum Open Source** | 0 $ | Lo mismo + DNI/pasaporte y custodiar tú la clave | Igual que la anterior |
| **Microsoft Store** | 19 USD una vez (cuenta de desarrollador individual) | Subir el paquete; Microsoft lo firma y lo reparte | **Sí, y sin certificado**: la Store firma por ti y se salta SAC y SmartScreen. Comisión del 15 % si cobras dentro de la Store |
| **Azure Trusted Signing** | ~10 USD/mes | Verificación de identidad | Sí, garantizado. El más barato que no depende de ser FLOSS |
| **Certificado OV** (Sectigo, SSL.com…) | 200–400 $/año | Empresa o autónomo dado de alta | Sí |
| **Autofirmado** (el que usa `build/`) | 0 $ | — | **No sirve**: SAC bloquea igual |

**Recomendación:** pedir **SignPath Foundation** ahora (es gratis y ya está todo
preparado en `.github/workflows/release.yml`). Si lo rechazan por el servicio de pago,
la salida más barata es **Azure Trusted Signing** (~10 USD/mes) o publicar en la
**Microsoft Store** (19 USD una vez), que además te da escaparate para que la gente
descargue la app.

Mientras no haya firma, el `.zip` que se descargue de la web saldrá bloqueado en
equipos con Smart App Control: es la razón por la que el `.apk` de Android se puede
repartir hoy mismo y el de Windows no.
