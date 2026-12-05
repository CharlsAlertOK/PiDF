// portal · abre el panel de facturación de Stripe para que el usuario cambie de
// plan, actualice la tarjeta o cancele por su cuenta.
//
// Cuerpo: { origin: "https://pidf.app" }
// Respuesta: { url }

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
        return new Response("ok", { headers: json({}, 200, origin).headers });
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

    const { data } = await admin()
        .from("licenses")
        .select("stripe_customer")
        .eq("account_id", accountId)
        .maybeSingle();

    const customer = data?.stripe_customer as string | undefined;
    if (!customer) {
        return json({ error: "Todavía no has comprado nada." }, 404, origin);
    }

    let vuelta = "https://pidf.app/panel";
    try {
        const body = await req.json();
        if (body?.origin) {
            vuelta = `${String(body.origin).replace(/\/+$/, "")}/panel`;
        }
    } catch {
        // sin cuerpo: se usa la de siempre
    }

    const sesion = await stripe.billingPortal.sessions.create({
        customer,
        return_url: vuelta,
    });
    return json({ url: sesion.url }, 200, origin);
});
