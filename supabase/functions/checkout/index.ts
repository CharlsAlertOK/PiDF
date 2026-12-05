// checkout · crea la página de pago de Stripe para un plan de πDF
//
// La llama la web (y la app, abriendo esa misma página en el navegador). Nunca
// ve la tarjeta: Stripe cobra y luego avisa al webhook.
//
// Cuerpo: { plan: "puntos_100_mes", origin: "https://pidf.app" }
// Respuesta: { url } — a dónde mandar al usuario.

import Stripe from "npm:stripe@17";
import {
    accountOf,
    admin,
    json,
    userFromRequest,
} from "../_shared/supabase.ts";

const stripe = new Stripe(Deno.env.get("STRIPE_SECRET_KEY")!, {
    apiVersion: "2025-02-24.acacia",
    httpClient: Stripe.createFetchHttpClient(),
});

Deno.serve(async (req) => {
    const origin = req.headers.get("Origin");
    if (req.method === "OPTIONS") {
        return new Response("ok", { headers: corsHeaders(origin) });
    }
    if (req.method !== "POST") {
        return json({ error: "Método no permitido" }, 405, origin);
    }

    const user = await userFromRequest(req);
    if (!user) {
        return json({ error: "Entra en tu cuenta primero." }, 401, origin);
    }

    const accountId = await accountOf(user.id);
    if (!accountId) {
        return json({ error: "Tu cuenta no está dada de alta." }, 400, origin);
    }

    let body: { plan?: string; origin?: string };
    try {
        body = await req.json();
    } catch {
        return json({ error: "Falta el plan." }, 400, origin);
    }

    const db = admin();

    const { data: plan, error: planError } = await db
        .from("plans")
        .select("code, name, kind, interval, points, stripe_price, active")
        .eq("code", body.plan ?? "")
        .eq("active", true)
        .maybeSingle();

    if (planError) return json({ error: planError.message }, 500, origin);
    if (!plan?.stripe_price) {
        return json({ error: "Ese plan no existe." }, 404, origin);
    }

    const { data: licencia } = await db
        .from("licenses")
        .select("stripe_customer")
        .eq("account_id", accountId)
        .maybeSingle();

    let customer = (licencia?.stripe_customer as string | undefined) ??
        undefined;

    if (!customer) {
        const creado = await stripe.customers.create(
            {
                email: user.email ?? undefined,
                metadata: { account_id: accountId, user_id: user.id },
            },
            { idempotencyKey: `cliente-${accountId}` },
        );
        customer = creado.id;

        await db.from("licenses").upsert(
            {
                account_id: accountId,
                plan: "free",
                status: "active",
                stripe_customer: customer,
            },
            { onConflict: "account_id" },
        );
    }

    const vuelta = (body.origin || origin || "https://pidf.app").replace(
        /\/+$/,
        "",
    );
    const suscripcion = plan.interval !== "once";

    const sesion = await stripe.checkout.sessions.create({
        mode: suscripcion ? "subscription" : "payment",
        customer,
        client_reference_id: accountId,
        line_items: [{ price: plan.stripe_price, quantity: 1 }],
        allow_promotion_codes: true,
        automatic_tax: { enabled: true },
        customer_update: { address: "auto" },
        success_url: `${vuelta}/panel?pago=ok&plan=${
            encodeURIComponent(plan.code)
        }`,
        cancel_url: `${vuelta}/panel?pago=cancel`,
        metadata: { account_id: accountId, plan_code: plan.code },
        ...(suscripcion
            ? {
                subscription_data: {
                    metadata: { account_id: accountId, plan_code: plan.code },
                },
            }
            : {
                payment_intent_data: {
                    metadata: { account_id: accountId, plan_code: plan.code },
                },
            }),
    });

    if (!sesion.url) {
        return json(
            { error: "Stripe no devolvió una dirección de pago." },
            502,
            origin,
        );
    }
    return json({ url: sesion.url }, 200, origin);
});

function corsHeaders(origin: string | null) {
    return json({}, 200, origin).headers;
}
