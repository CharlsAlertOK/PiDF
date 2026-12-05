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

1. Stripe → **Developers → Webhooks → Add endpoint**.
2. URL: `https://gyzzubmlwlgjmvzdbmvi.supabase.co/functions/v1/stripe-webhook`.
3. Eventos: `checkout.session.completed`, `invoice.paid`,
   `invoice.payment_failed`, `customer.subscription.updated`,
   `customer.subscription.deleted`.
4. Copiar el `whsec_…` y guardarlo con `supabase secrets set`.

### Panel de cliente

Stripe → **Settings → Billing → Customer portal**: activar cancelación,
cambio de plan, actualización de tarjeta y facturas; los tres planes deben
aparecer disponibles para cambiar.

## Probar sin cobrar de verdad

Los precios están en modo real. Para probar, crear los mismos precios en modo
de prueba (Stripe permite copiarlos) y usar la tarjeta **4242 4242 4242 4242**.
