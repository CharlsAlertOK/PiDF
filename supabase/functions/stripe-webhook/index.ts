// stripe-webhook · lo que pasa cuando alguien paga
//
// Stripe llama aquí después de cada compra o renovación. Es el único sitio que
// escribe licencias y puntos: la app y la web solo leen.
//
// Eventos escuchados:
//   checkout.session.completed      compra terminada (puntos sueltos o suscripción)
//   invoice.paid                    cobro de un periodo (aquí se dan los puntos del mes)
//   invoice.payment_failed          la tarjeta falló
//   customer.subscription.updated   cambio de plan, cancelación programada
//   customer.subscription.deleted   suscripción terminada
//
// Cada evento se apunta en `stripe_events`: Stripe reintenta los avisos y sin
// esta tabla un reintento regalaría los puntos dos veces.

import Stripe from "npm:stripe@17";
import { admin, json } from "../_shared/supabase.ts";

const stripe = new Stripe(Deno.env.get("STRIPE_SECRET_KEY")!, {
    apiVersion: "2025-02-24.acacia",
    httpClient: Stripe.createFetchHttpClient(),
});

const secreto = Deno.env.get("STRIPE_WEBHOOK_SECRET")!;

Deno.serve(async (req) => {
    if (req.method !== "POST") {
        return json({ error: "Método no permitido" }, 405);
    }

    const firma = req.headers.get("stripe-signature") ?? "";
    const cuerpo = await req.text();

    let evento: Stripe.Event;
    try {
        evento = await stripe.webhooks.constructEventAsync(
            cuerpo,
            firma,
            secreto,
        );
    } catch (e) {
        console.error("firma inválida", e);
        return json({ error: "Firma no válida" }, 400);
    }

    const db = admin();

    const { data: visto } = await db.from("stripe_events").select("id").eq(
        "id",
        evento.id,
    ).maybeSingle();
    if (visto) return json({ received: true, repetido: true });

    try {
        switch (evento.type) {
            case "checkout.session.completed":
                await alTerminarPago(
                    evento.data.object as Stripe.Checkout.Session,
                );
                break;

            case "invoice.paid":
                await alCobrarPeriodo(evento.data.object as Stripe.Invoice);
                break;

            case "invoice.payment_failed":
                await alFallarPago(evento.data.object as Stripe.Invoice);
                break;

            case "customer.subscription.updated":
                await alCambiarSuscripcion(
                    evento.data.object as Stripe.Subscription,
                );
                break;

            case "customer.subscription.deleted":
                await alTerminarSuscripcion(
                    evento.data.object as Stripe.Subscription,
                );
                break;

            default:
                break;
        }

        await db.from("stripe_events").insert({
            id: evento.id,
            type: evento.type,
            payload: evento,
        });
        return json({ received: true });
    } catch (e) {
        console.error("error procesando", evento.type, e);
        // 500 hace que Stripe reintente más tarde.
        return json({ error: String(e) }, 500);
    }
});

type PlanFila = {
    code: string;
    kind: "points" | "unlimited";
    interval: string;
    points: number;
};

async function planDe(
    code: string | null | undefined,
): Promise<PlanFila | null> {
    if (!code) return null;
    const { data } = await admin()
        .from("plans")
        .select("code, kind, interval, points")
        .eq("code", code)
        .maybeSingle();
    return (data as PlanFila | null) ?? null;
}

/**
 * Fin del periodo actual de una suscripción, en ISO, o null si no viene.
 *
 * En las versiones nuevas de la API de Stripe el campo se mudó de la
 * suscripción a sus elementos (`items`): con el evento serializado a
 * 2026-11-18.endive, `sub.current_period_end` ya no existe y multiplicarlo
 * por 1000 daba NaN → `RangeError: Invalid time value` (HTTP 500). Se mira
 * primero en los elementos y después en el sitio antiguo.
 */
function finDePeriodo(sub: Stripe.Subscription): string | null {
    const elementos = (sub as unknown as {
        items?: { data?: Array<{ current_period_end?: number }> };
    }).items?.data ?? [];

    const finales = elementos
        .map((item) => item.current_period_end)
        .filter((valor): valor is number => typeof valor === "number");

    if (finales.length === 0) {
        const antiguo = (sub as unknown as { current_period_end?: number })
            .current_period_end;
        if (typeof antiguo === "number") finales.push(antiguo);
    }

    if (finales.length === 0) return null;

    // Si hay varios elementos, el periodo común termina en el más tardío.
    const fecha = new Date(Math.max(...finales) * 1000);
    return Number.isNaN(fecha.getTime()) ? null : fecha.toISOString();
}

async function cuentaDe(customer: string | null | undefined) {
    if (!customer) return null;
    const { data } = await admin()
        .from("licenses")
        .select("account_id")
        .eq("stripe_customer", customer)
        .maybeSingle();
    return (data?.account_id as string | undefined) ?? null;
}

/** Compra terminada en la página de pago. */
async function alTerminarPago(sesion: Stripe.Checkout.Session) {
    const cuenta =
        (sesion.metadata?.account_id ?? sesion.client_reference_id) as
            | string
            | undefined;
    if (!cuenta) return;

    const plan = await planDe(sesion.metadata?.plan_code);

    if (sesion.mode === "payment") {
        // Puntos sueltos: se ingresan ya, valen un año.
        if (plan && plan.points > 0) {
            await admin().rpc("grant_credits", {
                p_account: cuenta,
                p_points: plan.points,
                p_source: "purchase",
                p_reason: `Compra de ${plan.points} puntos`,
                p_expires_at: new Date(Date.now() + 365 * 86400_000)
                    .toISOString(),
                p_ref: sesion.id,
            });
        }
        return;
    }

    // Suscripción: la licencia se activa; los puntos llegan con `invoice.paid`.
    await admin()
        .from("licenses")
        .upsert(
            {
                account_id: cuenta,
                plan: "pro",
                status: "active",
                plan_code: plan?.code ?? null,
                stripe_customer: sesion.customer as string,
                stripe_subscription: sesion.subscription as string,
                updated_at: new Date().toISOString(),
            },
            { onConflict: "account_id" },
        );
}

/** Cobro de un periodo: aquí se renuevan los puntos y la fecha de fin. */
async function alCobrarPeriodo(factura: Stripe.Invoice) {
    const suscripcionId = factura.subscription as string | null;
    const cuenta = await cuentaDe(factura.customer as string | null);
    if (!cuenta) return;

    let planCode: string | null = null;
    let fin: string | null = null;

    if (suscripcionId) {
        const sub = await stripe.subscriptions.retrieve(suscripcionId);
        planCode = (sub.metadata?.plan_code as string | undefined) ?? null;
        fin = finDePeriodo(sub);
    }

    const plan = await planDe(planCode);

    await admin()
        .from("licenses")
        .upsert(
            {
                account_id: cuenta,
                plan: "pro",
                status: "active",
                plan_code: plan?.code ?? null,
                valid_until: fin,
                updated_at: new Date().toISOString(),
            },
            { onConflict: "account_id" },
        );

    // Puntos del mes: caducan al terminar el periodo, así no se acumulan.
    if (plan?.kind === "points" && plan.points > 0) {
        await admin().rpc("grant_credits", {
            p_account: cuenta,
            p_points: plan.points,
            p_source: "subscription",
            p_reason: "Puntos del mes",
            p_expires_at: fin,
            p_ref: factura.id,
        });
    }
}

async function alFallarPago(factura: Stripe.Invoice) {
    const cuenta = await cuentaDe(factura.customer as string | null);
    if (!cuenta) return;

    await admin()
        .from("licenses")
        .update({ status: "past_due", updated_at: new Date().toISOString() })
        .eq("account_id", cuenta);
}

async function alCambiarSuscripcion(sub: Stripe.Subscription) {
    const cuenta = await cuentaDe(sub.customer as string | null);
    if (!cuenta) return;

    const activa = sub.status === "active" || sub.status === "trialing";
    const fin = finDePeriodo(sub);

    const fila: Record<string, unknown> = {
        account_id: cuenta,
        plan: activa ? "pro" : "free",
        status: activa
            ? "active"
            : sub.status === "past_due" || sub.status === "unpaid"
            ? "past_due"
            : "cancelled",
        plan_code: (sub.metadata?.plan_code as string | undefined) ?? null,
        stripe_subscription: sub.id,
        updated_at: new Date().toISOString(),
    };

    // Sin fecha legible se deja la que hubiera: no se borra valid_until.
    if (fin) fila.valid_until = fin;

    await admin()
        .from("licenses")
        .upsert(fila, { onConflict: "account_id" });
}

async function alTerminarSuscripcion(sub: Stripe.Subscription) {
    const cuenta = await cuentaDe(sub.customer as string | null);
    if (!cuenta) return;

    await admin()
        .from("licenses")
        .update({
            plan: "free",
            status: "cancelled",
            plan_code: null,
            stripe_subscription: null,
            updated_at: new Date().toISOString(),
        })
        .eq("account_id", cuenta);
}
