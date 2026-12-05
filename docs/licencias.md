# Gratis para editar, de pago para imprimir a distancia

## Qué es gratis y qué no

πDF es **software libre con licencia GPL-3.0**: el programa completo se puede usar,
copiar, estudiar y modificar sin pagar nada. Lo que se vende es **el servicio en la
nube**, porque ese no vive en el ordenador del usuario sino en un servidor que hay
que mantener.

| Función | Gratis | Con licencia |
|---|---|---|
| Abrir, ver, buscar texto, miniaturas | ✔ | ✔ |
| Organizar páginas: mover, borrar, girar, unir, dividir, extraer | ✔ | ✔ |
| Recortar y detectar etiquetas 4×6 | ✔ | ✔ |
| Imprimir en las impresoras de tu equipo | ✔ | ✔ |
| Anotar, firmar, formularios, OCR (cuando lleguen) | ✔ | ✔ |
| Imprimir a distancia desde otro dispositivo | — | ✔ |
| Compartir impresoras con otras cuentas | — | ✔ |
| Misma cuenta en Windows, Android e iOS | — | ✔ |
| Historial de 30 días en la nube con descarga | — | ✔ |
| Restablecer contraseña y gestionar dispositivos | — | ✔ |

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

Precio razonable: suscripción de 2–4 €/mes o 20–30 €/año por cuenta, con la edición
local siempre gratis. Sirve para pagar el servidor y el certificado sin obligar a nadie
a pagar para editar sus PDF.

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
