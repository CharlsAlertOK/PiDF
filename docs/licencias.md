# Gratis para editar, de pago para imprimir a distancia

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
3. **Pago**: Stripe (1,5 % + 0,25 € por cobro en la UE) o PayPal. Aquí es donde el
   «todo gratis» se acaba: ningún cobro electrónico es gratis, pero solo se paga
   comisión cuando alguien compra.
4. **Activación de la licencia**: un webhook de Stripe escribe en `licenses` con la
   clave de servicio (`service_role`), que **nunca** va en la app.

## Los tres planes

| Plan | Precio | Qué incluye |
|---|---|---|
| **Gratis** | 0 € | Todo lo que pasa en tu equipo, sin límite y sin cuenta |
| **Puntos** | **1,99 €/mes** (19,99 €/año) | 100 puntos al mes que se gastan al usar la nube |
| **Puntos sueltos** | **4,99 € = 300 puntos** | Compra única, sin suscripción; valen 12 meses |
| **Ilimitado** | **3,99 €/mes** (29,99 €/año) | Uso razonable: hasta 2.000 páginas al mes |

- Los puntos de la suscripción **no se acumulan** de un mes a otro; los comprados duran un año.
- El **ilimitado** no es infinito: a partir de 2.000 páginas al mes se avisa y el exceso se cobra
  en puntos. Así una cuenta que automatiza miles de impresiones no deja sin servicio a las demás.
- Los precios son por **cuenta**, no por dispositivo: la misma cuenta puede estar abierta en todos
  los equipos que se quiera.

### Por qué tan barato

Lo que cuesta de verdad el servicio:

| Concepto | Coste |
|---|---|
| Supabase Pro (base de datos, archivos y 5 GB de salida) | 25 $/mes ≈ 23 € |
| Dominio | ~1 €/mes |
| Cloudflare Workers y Pages | 0 € hasta 100.000 peticiones al día |
| Correo transaccional | 0 € hasta 3.000 al mes |
| **Fijo** | **≈ 24 €/mes** |
| Un trabajo enviado a imprimir (200 KB, 30 días, salida) | **menos de 0,001 €** |

Con la comisión de Stripe (1,5 % + 0,25 € en la UE):

| | Puntos 1,99 € | Ilimitado 3,99 € |
|---|---|---|
| Comisión | 0,28 € | 0,31 € |
| Queda | **1,71 €** | **3,68 €** |
| Suscriptores para cubrir los 24 € fijos | **15** | **7** |

Con 1.000 suscriptores a 2,99 € de media quedan unos **2.600 €/mes** después de comisiones e
infraestructura.

### Comparación con lo que hay

| Servicio | Su plan de pago | Al mes |
|---|---|---|
| Adobe Acrobat Pro | 27,99 €/mes | ~28 € |
| Smallpdf Pro | ~9 €/mes | ~9 € |
| iLovePDF Premium | 4–7 €/mes | ~4–7 € |
| Sejda | ~5,50 €/mes | ~5,50 € |
| EaseUS PDF Editor | ~60 €/año | ~5 € |
| PDF24 | gratis con publicidad | 0 € |
| **πDF, ilimitado** | 29,99 €/año | **2,50 €** |

Y con una diferencia que los demás no tienen: **la edición en tu equipo es gratis para siempre**;
solo se paga la nube.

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
- Si cobras desde España, necesitas **facturación** (Stripe la genera) y darte de alta
  para el IVA de servicios digitales.
- La GPL-3.0 obliga a publicar el código de la app, no el de la web ni el del servidor:
  el servicio puede ser privado.

## Cómo firmar la aplicación: las opciones, con lo que cuestan

Firmar es lo que hace que Windows (Smart App Control) deje de bloquear el programa.

| Opción | Coste | Qué piden | ¿Vale con cobrar el servicio? |
|---|---|---|---|
| **SignPath Foundation** | 0 € | Proyecto FLOSS con licencia OSI, repositorio público, CI | La app es GPL-3.0 y sigue siendo gratis: **se puede pedir**. La aprobación no está garantizada, porque el servicio de pago puede levantar dudas |
| **Certum Open Source** | 0 € | Lo mismo + DNI/pasaporte y custodiar tú la clave | Igual que la anterior |
| **Microsoft Store** | 19 USD una vez (cuenta de desarrollador individual) | Subir el paquete; Microsoft lo firma y lo reparte | **Sí, y sin certificado**: la Store firma por ti y se salta SAC y SmartScreen. Comisión del 15 % si cobras dentro de la Store |
| **Azure Trusted Signing** | ~10 USD/mes | Verificación de identidad | Sí, garantizado. El más barato que no depende de ser FLOSS |
| **Certificado OV** (Sectigo, SSL.com…) | 200–400 €/año | Empresa o autónomo dado de alta | Sí |
| **Autofirmado** (el que usa `build/`) | 0 € | — | **No sirve**: SAC bloquea igual |

**Recomendación:** pedir **SignPath Foundation** ahora (es gratis y ya está todo
preparado en `.github/workflows/release.yml`). Si lo rechazan por el servicio de pago,
la salida más barata es **Azure Trusted Signing** (~10 USD/mes) o publicar en la
**Microsoft Store** (19 USD una vez), que además te da escaparate para que la gente
descargue la app.

Mientras no haya firma, el `.zip` que se descargue de la web saldrá bloqueado en
equipos con Smart App Control: es la razón por la que el `.apk` de Android se puede
repartir hoy mismo y el de Windows no.
