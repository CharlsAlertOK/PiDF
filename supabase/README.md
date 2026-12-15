# Nube de πDF (Supabase)

Todo lo que hace falta para que funcione la parte de pago y el control de
dispositivos. Las migraciones ya están aplicadas en el proyecto `pidf-cloud`
(`gyzzubmlwlgjmvzdbmvi`).

## Lo que hay

| Migración | Qué crea |
|---|---|
| `001_print_cloud.sql` | Impresoras, trabajos, archivos |
| `002_sharing.sql` | Compartir impresoras entre cuentas |
| `003_audit.sql` | Registro de lo que pasa |
| `004_licenses.sql` | `licenses`, `has_premium`, `my_license` y los candados |
| `005_account_on_signup.sql` | Crea cuenta y miembro al registrarse |
| `006_admin.sql` | Pedidos, devoluciones y panel de administración |
| `007_plans.sql` | `plans` (los 5 precios de Stripe), puntos por lotes, `stripe_events` |
| `008_devices.sql` | `devices`, `register_device`, `device_heartbeat`, cierres de sesión |
| `009_grants.sql` | Permisos de las tablas nuevas para `service_role` y `authenticated` |
| `010_ledger_admin.sql` | El libro de puntos no bloquea el borrado de una cuenta |
| `011_devices_key_unique.sql` | El índice de `device_key` pasa a único a secas: con el parcial, `register_device` fallaba con `42P10` y ningún equipo podía entrar |

## Funciones (Edge Functions)

| Función | Para qué |
|---|---|
| `checkout` | Crea la página de pago de Stripe para un plan |
| `stripe-webhook` | Da los puntos y activa la licencia cuando Stripe cobra |
| `portal` | Abre el panel de facturación de Stripe |
| `session-revoke` | Cierra la sesión en otros equipos |

### Desplegar

Las cuatro funciones están desplegadas y responden (las tres privadas devuelven
401 sin sesión; el webhook pide su firma).

Para volver a desplegarlas hace falta un **token de acceso personal** de Supabase
(<https://supabase.com/dashboard/account/tokens>) guardado en la variable
`SUPABASE_ACCESS_TOKEN`:

```powershell
$env:SUPABASE_ACCESS_TOKEN = "sbp_..."
npx supabase functions deploy checkout portal stripe-webhook session-revoke --project-ref gyzzubmlwlgjmvzdbmvi --yes
```

### Secretos

```powershell
npx supabase secrets set --project-ref gyzzubmlwlgjmvzdbmvi `
  STRIPE_SECRET_KEY="rk_live_..." `
  STRIPE_WEBHOOK_SECRET="whsec_..."
```

`SUPABASE_URL`, `SUPABASE_ANON_KEY` y `SUPABASE_SERVICE_ROLE_KEY` los pone
Supabase sola; no hay que configurarlas.

## Stripe

Cuenta: **Pidf.app (Tech Solutions LLC)**, `acct_1UjQeCItT0zQfkmZ`, en modo real.

### Precios creados (5 de diciembre de 2026)

| Código (`plans.code`) | Precio | `price_…` |
|---|---|---|
| `puntos_100_mes` | 1,99 $ / mes | `price_1UjQzWItT0zQfkmZGgFefNgZ` |
| `puntos_100_ano` | 19,99 $ / año | `price_1UjQzWItT0zQfkmZxN1dYn3e` |
| `puntos_300_unico` | 4,99 $ una vez | `price_1UjR02ItT0zQfkmZqRtSvF3L` |
| `ilimitado_mes` | 3,99 $ / mes | `price_1UjR0XItT0zQfkmZyYRZytrz` |
| `ilimitado_ano` | 29,99 $ / año | `price_1UjR0XItT0zQfkmZC10IK7L3` |

Productos: `prod_Vkwtl0HUYHchHV` (Puntos), `prod_Vkwt9dvLZyQugt` (Puntos
sueltos) y `prod_VkwucG2sq27pQM` (Ilimitado). Los identificadores están también
en la tabla `plans`, así que ni la web ni la app llevan precios escritos a mano.

### Webhook

Ya está creado y activo (`we_1UjRVQItT0zQfkmZXCU1LDBN`), apuntando a
`https://gyzzubmlwlgjmvzdbmvi.supabase.co/functions/v1/stripe-webhook` con los
cinco eventos: `checkout.session.completed`, `invoice.paid`,
`invoice.payment_failed`, `customer.subscription.updated` y
`customer.subscription.deleted`.

Si hay que rehacerlo: Stripe → **Developers → Webhooks → Add endpoint**, misma
URL y mismos eventos; después copiar el `whsec_…` con `supabase secrets set`.

### Panel de cliente

Stripe → **Settings → Billing → Customer portal**: activar cancelación,
cambio de plan, actualización de tarjeta y facturas; los tres planes deben
aparecer disponibles para cambiar.

## Probar sin cobrar de verdad

Los precios están en modo real. Para probar, crear los mismos precios en modo
de prueba (Stripe permite copiarlos) y usar la tarjeta **4242 4242 4242 4242**.

## Estado (5 de diciembre de 2026)

Comprobado de punta a punta con un usuario de prueba, que luego se borró:

| Paso | Resultado |
|---|---|
| Alta de usuario | la cuenta y el miembro se crean solos (`on_auth_user_created_account`) |
| `checkout` con sesión real | devuelve una URL de `checkout.stripe.com` |
| `stripe-webhook` con un evento firmado | responde 200 y apunta el evento |
| Puntos de una compra de 300 | lote de 300 y movimiento con saldo 300 |
| Reenvío del mismo evento | `{"repetido":true}` y **no** duplica los puntos |
| Webhook sin firma | 400 |
| `checkout`, `portal` y `session-revoke` sin sesión | 401 |

**Actualización (15 de diciembre de 2026):** el portal de cliente **ya está activado** con
cambio de plan (Puntos e Ilimitado, mensual y anual), cancelación, facturas y tarjeta.
También se corrigió `stripe-webhook`: la API nueva de Stripe (`2026-11-18.endive`) ya no
trae `current_period_end` en la suscripción sino en `items.data[]`, y el cálculo antiguo
daba `RangeError: Invalid time value` (HTTP 500 en cada `customer.subscription.updated`).
Ahora `finDePeriodo()` mira los elementos y, si no, el sitio antiguo.
